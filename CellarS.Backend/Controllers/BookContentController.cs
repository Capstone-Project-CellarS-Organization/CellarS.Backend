using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Azure;
using CellarS.Backend.Data;
using CellarS.Backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Route("api/books/{bookId:int}/content")]
public sealed class BookContentController : ControllerBase
{
    private const long MaximumPdfSize = 50 * 1024 * 1024;

    private readonly AppDbContext _db;
    private readonly BookContentStorage _storage;
    private readonly ILogger<BookContentController> _logger;

    public BookContentController(
        AppDbContext db,
        BookContentStorage storage,
        ILogger<BookContentController> logger)
    {
        _db = db;
        _storage = storage;
        _logger = logger;
    }

    [HttpPost]
    [Authorize(Roles = "Reader,Publisher")]
    [RequestSizeLimit(MaximumPdfSize + 64 * 1024)]
    public async Task<IActionResult> Upload(
        int bookId,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(new
            {
                error = "Invalid user token."
            });
        }

        if (file is null
            || file.Length == 0
            || file.Length > MaximumPdfSize)
        {
            return BadRequest(new
            {
                error = "Choose a PDF file smaller than 50 MB."
            });
        }

        if (!string.Equals(
            Path.GetExtension(file.FileName),
            ".pdf",
            StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new
            {
                error = "Only PDF books are supported."
            });
        }

        var book = await _db.Books.FirstOrDefaultAsync(
            b => b.BookId == bookId
                && b.PublisherId == userId,
            cancellationToken);

        if (book is null)
        {
            return NotFound(new
            {
                error = "Book not found for this publisher."
            });
        }

        if (book.Status == "Approved")
        {
            return Conflict(new
            {
                error = "Published book files cannot be replaced."
            });
        }

        await using var input = file.OpenReadStream();

        var signature = new byte[5];

        var signatureLength = await input.ReadAtLeastAsync(
            signature,
            signature.Length,
            throwOnEndOfStream: false,
            cancellationToken: cancellationToken);

        if (signatureLength != signature.Length
            || !signature.AsSpan().SequenceEqual("%PDF-"u8))
        {
            return BadRequest(new
            {
                error = "The selected file is not a valid PDF."
            });
        }

        input.Position = 0;

        try
        {
            await _storage.UploadAsync(
                bookId,
                input,
                cancellationToken);

            return NoContent();
        }
        catch (RequestFailedException exception)
            when (exception.Status is 409 or 412)
        {
            return Conflict(new
            {
                error = "A PDF already exists for this book."
            });
        }
        catch (RequestFailedException exception)
        {
            _logger.LogError(
                exception,
                "Azure PDF upload failed for book {BookId}.",
                bookId);

            return StatusCode(503, new
            {
                error =
                    "Book storage is unavailable. Please retry the PDF upload."
            });
        }
    }

    [HttpGet]
    [Authorize(Roles = "Reader,Student")]
    public async Task<IActionResult> Read(
        int bookId,
        CancellationToken cancellationToken)
    {
        Response.Headers["X-CellarS-Server-Time-Utc"] = DateTime.UtcNow.ToString("O");
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(new
            {
                error = "Invalid user token."
            });
        }

        if (!await CanReadBook(
            userId,
            bookId,
            cancellationToken))
        {
            return NotFound(new
            {
                error =
                    "This book is not available in your library or assigned classes."
            });
        }

        try
        {
            var stream = await _storage.OpenReadAsync(
                bookId,
                cancellationToken);

            Response.Headers.CacheControl = "private, no-store";

            return File(
                stream,
                "application/pdf",
                enableRangeProcessing: true);
        }
        catch (RequestFailedException exception)
            when (exception.ErrorCode == "BlobNotFound")
        {
            return NotFound(new
            {
                error = "The publisher has not uploaded this book yet."
            });
        }
        catch (RequestFailedException exception)
        {
            _logger.LogError(
                exception,
                "Azure PDF read failed for book {BookId}.",
                bookId);

            return StatusCode(503, new
            {
                error =
                    "Book storage is unavailable. Please try again."
            });
        }
    }

    [HttpHead]
    [Authorize(Roles = "Reader,Student")]
    public async Task<IActionResult> CheckAccess(
        int bookId,
        CancellationToken cancellationToken)
    {
        Response.Headers["X-CellarS-Server-Time-Utc"] = DateTime.UtcNow.ToString("O");
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(new
            {
                error = "Invalid user token."
            });
        }

        try
        {
            return await CanReadBook(
                    userId,
                    bookId,
                    cancellationToken)
                && await _storage.ExistsAsync(
                    bookId,
                    cancellationToken)
                ? NoContent()
                : NotFound(new
                {
                    error = "This book is not available."
                });
        }
        catch (RequestFailedException exception)
        {
            _logger.LogError(
                exception,
                "Azure PDF access check failed for book {BookId}.",
                bookId);

            return StatusCode(503, new
            {
                error =
                    "Book storage is unavailable. Please try again."
            });
        }
    }

    private async Task<bool> CanReadBook(
        int userId,
        int bookId,
        CancellationToken cancellationToken)
    {
        var book = await _db.Books
            .AsNoTracking()
            .FirstOrDefaultAsync(
                b => b.BookId == bookId
                    && b.Status == "Approved",
                cancellationToken);

        if (book is null || !book.HasBorrowableRights)
            return false;

        if (User.IsInRole("Reader"))
        {
            return await _db.Loans.AnyAsync(
                loan => loan.ReaderId == userId
                    && loan.BookId == bookId
                    && loan.Status == "Active"
                    && loan.ReturnedAt == null
                    && loan.DueAt > DateTime.UtcNow,
                cancellationToken);
        }

        if (User.IsInRole("Student"))
        {
            return await _db.ClassBooks.AnyAsync(
                assignment => assignment.BookId == bookId
                    && assignment.Class.StudentClasses.Any(
                        enrollment =>
                            enrollment.StudentId == userId),
                cancellationToken);
        }

        return false;
    }

    private bool TryGetUserId(out int userId)
    {
        var subject =
            User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        return int.TryParse(subject, out userId);
    }
}