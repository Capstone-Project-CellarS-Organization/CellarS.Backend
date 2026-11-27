using System.Security.Claims;
using Azure;
using CellarS.Backend.Data;
using CellarS.Backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Route("api/recommendations")]
[Authorize(Roles = "Reader")]
public sealed class RecommendationsController(
    AppDbContext db,
    RecommendationService service,
    ILogger<RecommendationsController> logger) : ControllerBase
{
    private async Task<int?> ReaderId(CancellationToken ct)
    {
        var claim =
            User.FindFirstValue(ClaimTypes.NameIdentifier) ??
            User.FindFirstValue("sub");

        if (!int.TryParse(claim, out var id) || id <= 0)
        {
            return null;
        }

        return await db.Readers.AnyAsync(
            r => r.UserId == id &&
                 r.User.IsActive &&
                 r.User.EmailVerified,
            ct)
            ? id
            : null;
    }

    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] int limit = 8,
        CancellationToken ct = default)
    {
        var id = await ReaderId(ct);

        if (id == null)
        {
            return Unauthorized();
        }

        try
        {
            return Ok(await service.GetAsync(id.Value, limit, ct));
        }
        catch (RequestFailedException ex)
        {
            logger.LogError(
                ex,
                "Cannot check recommendation PDF availability.");

            return StatusCode(503, new
            {
                message = "Book storage is unavailable. Please try again."
            });
        }
    }

    [HttpPost("{bookId:int}/dismiss")]
    public async Task<IActionResult> Dismiss(
        int bookId,
        CancellationToken ct)
    {
        var id = await ReaderId(ct);

        if (id == null)
        {
            return Unauthorized();
        }

        if (!await db.Books.AnyAsync(
            b => b.BookId == bookId && b.Status == "Approved",
            ct))
        {
            return NotFound(new
            {
                message = "Book is no longer available."
            });
        }

        await service.DismissAsync(id.Value, bookId, ct);

        return NoContent();
    }

    public sealed record DismissedBook(
    int BookId,
    string Title,
    string Author,
    string? CoverImageUrl);

    [HttpGet("dismissed")]
    [ResponseCache(
        NoStore = true,
        Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetDismissed(
        CancellationToken ct)
    {
        var id = await ReaderId(ct);

        if (id is null)
            return Unauthorized();

        // Return each book once, even if older data contains
        // multiple recommendation records for that book.
        var books = await db.Books
            .AsNoTracking()
            .Where(b => b.Recommendations.Any(r =>
                r.UserId == id.Value && r.IsDismissed))
            .OrderBy(b => b.Title)
            .ThenBy(b => b.BookId)
            .Select(b => new DismissedBook(
                b.BookId,
                b.Title,
                b.Author,
                b.CoverImageUrl))
            .ToListAsync(ct);

        return Ok(books);
    }

    [HttpDelete("{bookId:int}/dismiss")]
    public async Task<IActionResult> Restore(
        int bookId,
        CancellationToken ct)
    {
        var id = await ReaderId(ct);

        if (id is null)
            return Unauthorized();

        // Clear all matching dismissals for this reader only.
        // Preserve the recommendation records and their history.
        await db.Recommendations
            .Where(r =>
                r.UserId == id.Value
                && r.BookId == bookId
                && r.IsDismissed)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    r => r.IsDismissed,
                    false),
                ct);

        return NoContent();
    }
}