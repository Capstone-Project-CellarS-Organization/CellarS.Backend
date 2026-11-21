
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Azure.Storage.Blobs;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Route("api/reading-progress")]
[Authorize(Roles = "Reader,Student")]
public sealed class ReadingProgressController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly BlobContainerClient _container;

    public ReadingProgressController(
        AppDbContext db,
        BlobServiceClient blobServiceClient)
    {
        _db = db;
        _container = blobServiceClient
            .GetBlobContainerClient("book-content");
    }

    public sealed class UpdateReadingProgressRequest
    {
        public decimal ProgressPct { get; set; }
        public string? CurrentLocation { get; set; }
    }

    // GET /api/reading-progress/{bookId}
    // Get the current user's reading progress.
    [HttpGet("{bookId:int}")]
    public async Task<IActionResult> GetProgress(
        int bookId,
        CancellationToken cancellationToken)
    {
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
                error = "This book is not available in your library or assigned classes."
            });
        }

        var progress = await _db.ReadingProgressEntries
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.UserId == userId &&
                     p.BookId == bookId,
                cancellationToken);

        if (progress == null)
        {
            return Ok(new
            {
                bookId,
                progressPct = 0m,
                currentLocation = (string?)null,
                lastOpenedAt = (DateTime?)null
            });
        }

        return Ok(new
        {
            progress.BookId,
            progress.ProgressPct,
            progress.CurrentLocation,
            progress.LastOpenedAt
        });
    }

    // PUT /api/reading-progress/{bookId}
    // Save or update the current user's reading progress.
    [HttpPut("{bookId:int}")]
    public async Task<IActionResult> UpdateProgress(
        int bookId,
        [FromBody] UpdateReadingProgressRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(new
            {
                error = "Invalid user token."
            });
        }

        if (request == null)
        {
            return BadRequest(new
            {
                error = "Reading progress is required."
            });
        }

        if (request.ProgressPct < 0m ||
            request.ProgressPct > 100m)
        {
            return BadRequest(new
            {
                error = "ProgressPct must be between 0 and 100."
            });
        }

        if (request.CurrentLocation?.Length > 500)
        {
            return BadRequest(new
            {
                error = "CurrentLocation must be 500 characters or fewer."
            });
        }

        if (!await CanReadBook(
            userId,
            bookId,
            cancellationToken))
        {
            return NotFound(new
            {
                error = "This book is not available in your library or assigned classes."
            });
        }

        var progress = await _db.ReadingProgressEntries
            .FirstOrDefaultAsync(
                p => p.UserId == userId &&
                     p.BookId == bookId,
                cancellationToken);

        var now = DateTime.UtcNow;

        if (progress == null)
        {
            progress = new ReadingProgress
            {
                UserId = userId,
                BookId = bookId,
                ProgressPct = request.ProgressPct,
                CurrentLocation = request.CurrentLocation,
                LastOpenedAt = now
            };

            _db.ReadingProgressEntries.Add(progress);
        }
        else
        {
            progress.ProgressPct = request.ProgressPct;
            progress.CurrentLocation = request.CurrentLocation;
            progress.LastOpenedAt = now;
        }

        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new
        {
            message = "Reading progress saved successfully.",
            progress.BookId,
            progress.ProgressPct,
            progress.CurrentLocation,
            progress.LastOpenedAt
        });
    }

    // Check whether the current user can read this book.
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

        if (book == null || !book.HasBorrowableRights)
        {
            return false;
        }

        // Check whether the PDF exists in Azure Blob Storage.
        var blob = _container.GetBlobClient($"{bookId}.pdf");

        var exists = await blob.ExistsAsync(cancellationToken);

        if (!exists.Value)
        {
            return false;
        }

        // Reader: must have an active, unexpired loan.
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

        // Student: book must be assigned to an enrolled class.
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

    // Extract the current user ID from JWT.
    private bool TryGetUserId(out int userId)
    {
        var subject =
            User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        return int.TryParse(subject, out userId);
    }
}
