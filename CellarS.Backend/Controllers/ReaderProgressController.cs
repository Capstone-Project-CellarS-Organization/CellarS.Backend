using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Route("api/readers/me/progress")]
[Authorize(Roles = "Reader,Student")]
public sealed class ReaderProgressController(AppDbContext db) : ControllerBase
{
    [HttpGet("{bookId:int}")]
    public async Task<IActionResult> Get(int bookId, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        if (!await CanReadAsync(userId, bookId, cancellationToken)) return NotFound();

        var progress = await db.ReadingProgressEntries.AsNoTracking()
            .Where(item => item.UserId == userId && item.BookId == bookId)
            .Select(item => new ReadingProgressResponse(item.ProgressPct, item.CurrentLocation, item.LastOpenedAt))
            .FirstOrDefaultAsync(cancellationToken);
        return Ok(progress ?? new ReadingProgressResponse(0, null, null));
    }

    [HttpPut("{bookId:int}")]
    public async Task<IActionResult> Save(
        int bookId,
        SaveReadingProgressRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        if (request.ProgressPct is < 0 or > 100)
            return BadRequest(new { error = "Reading progress must be between 0 and 100 percent." });
        if (request.CurrentLocation?.Length > 200)
            return BadRequest(new { error = "The reading position is too long." });
        if (!await CanReadAsync(userId, bookId, cancellationToken)) return NotFound();

        var progress = await db.ReadingProgressEntries
            .FirstOrDefaultAsync(item => item.UserId == userId && item.BookId == bookId, cancellationToken);
        if (progress is null)
        {
            progress = new ReadingProgress { UserId = userId, BookId = bookId };
            db.ReadingProgressEntries.Add(progress);
        }

        progress.ProgressPct = request.ProgressPct;
        progress.CurrentLocation = request.CurrentLocation;
        progress.LastOpenedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new ReadingProgressResponse(progress.ProgressPct, progress.CurrentLocation, progress.LastOpenedAt));
    }

    private async Task<bool> CanReadAsync(int userId, int bookId, CancellationToken cancellationToken)
    {
        var book = await db.Books.AsNoTracking()
            .FirstOrDefaultAsync(item => item.BookId == bookId && item.Status == "Approved", cancellationToken);
        if (book is null || !book.HasBorrowableRights) return false;

        if (User.IsInRole("Reader"))
        {
            var now = DateTime.UtcNow;
            return await db.Loans.AnyAsync(item => item.ReaderId == userId && item.BookId == bookId
                && item.Status == "Active" && item.ReturnedAt == null && item.DueAt > now, cancellationToken);
        }

        return await db.ClassBooks.AnyAsync(item => item.BookId == bookId
            && item.Class.StudentClasses.Any(enrollment => enrollment.StudentId == userId), cancellationToken);
    }

    private bool TryGetUserId(out int userId)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(subject, out userId);
    }
}

public sealed record SaveReadingProgressRequest(decimal ProgressPct, string? CurrentLocation);
public sealed record ReadingProgressResponse(decimal ProgressPct, string? CurrentLocation, DateTime? LastOpenedAt);
