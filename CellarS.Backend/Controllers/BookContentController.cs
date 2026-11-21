
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using CellarS.Backend.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Route("api/books/{bookId:int}/content")]
public sealed class BookContentController : ControllerBase
{
    private const long MaximumPdfSize = 50L * 1024 * 1024;
    private const string ContainerName = "book-content";

    private readonly AppDbContext _db;
    private readonly BlobContainerClient _container;

    public BookContentController(
        AppDbContext db,
        BlobServiceClient blobServiceClient)
    {
        _db = db;
        _container = blobServiceClient
            .GetBlobContainerClient(ContainerName);
    }

    [HttpPost]
    [Authorize(Roles = "Publisher")]
    [RequestSizeLimit(MaximumPdfSize + 64 * 1024)]
    public async Task<IActionResult> Upload(
        int bookId,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized(new { error = "Invalid user token." });

        if (file is null || file.Length == 0 ||
            file.Length > MaximumPdfSize)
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
            b => b.BookId == bookId &&
                 b.PublisherId == userId,
            cancellationToken);

        if (book is null)
            return NotFound(new
            {
                error = "Book not found for this publisher."
            });

        if (book.Status == "Approved")
            return Conflict(new
            {
                error = "Published book files cannot be replaced."
            });

        await using var input = file.OpenReadStream();

        var signature = new byte[5];

        var signatureLength = await input.ReadAsync(
            signature,
            cancellationToken);

        if (signatureLength != signature.Length ||
            !signature.AsSpan().SequenceEqual("%PDF-"u8))
        {
            return BadRequest(new
            {
                error = "The selected file is not a valid PDF."
            });
        }

        input.Position = 0;

        var blob = _container.GetBlobClient($"{bookId}.pdf");

        try
        {
            await blob.UploadAsync(
                input,
                new BlobUploadOptions
                {
                    HttpHeaders = new BlobHttpHeaders
                    {
                        ContentType = "application/pdf"
                    },
                    Conditions = new BlobRequestConditions
                    {
                        IfNoneMatch = ETag.All
                    }
                },
                cancellationToken);
        }
        catch (RequestFailedException ex)
            when (ex.Status == 409 || ex.Status == 412)
        {
            return Conflict(new
            {
                error = "A PDF already exists for this book."
            });
        }

        return NoContent();
    }

    [HttpGet]
    [Authorize(Roles = "Reader,Student")]
    public async Task<IActionResult> Read(
        int bookId,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized(new { error = "Invalid user token." });

        if (!await CanReadBook(
            userId, bookId, cancellationToken))
        {
            return NotFound(new
            {
                error = "This book is not available in your library or assigned classes."
            });
        }

        var blob = _container.GetBlobClient($"{bookId}.pdf");

        if (!(await blob.ExistsAsync(cancellationToken)).Value)
            return NotFound(new
            {
                error = "The PDF file is not available."
            });

        var download = await blob.DownloadStreamingAsync(
            cancellationToken: cancellationToken);

        return File(
            download.Value.Content,
            "application/pdf",
            enableRangeProcessing: false);
    }

    [HttpHead]
    [Authorize(Roles = "Reader,Student")]
    public async Task<IActionResult> CheckAccess(
        int bookId,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized(new { error = "Invalid user token." });

        if (!await CanReadBook(
            userId, bookId, cancellationToken))
        {
            return NotFound(new
            {
                error = "This book is not available."
            });
        }

        var blob = _container.GetBlobClient($"{bookId}.pdf");

        var exists = await blob.ExistsAsync(cancellationToken);

        return exists.Value
            ? NoContent()
            : NotFound(new { error = "PDF not found." });
    }

    private async Task<bool> CanReadBook(
        int userId,
        int bookId,
        CancellationToken cancellationToken)
    {
        var book = await _db.Books
            .AsNoTracking()
            .FirstOrDefaultAsync(
                b => b.BookId == bookId &&
                     b.Status == "Approved",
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
                        enrollment => enrollment.StudentId == userId),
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
