using System.Security.Claims;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Models.DTO;
using CellarS.Backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Authorize(Roles = "Reader")]
[Route("api/discovery/themes")]
public sealed class BookDiscoveryController(AppDbContext db, BookContentStorage storage) : ControllerBase
{
    private static readonly Dictionary<string, string[]> RelatedTerms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cozy"] = ["comfort", "friendship", "family", "home", "gentle"],
        ["comforting"] = ["comfort", "friendship", "family", "home", "gentle"],
        ["uplifting"] = ["hopeful", "inspiring", "happiness", "growth", "resilience"],
        ["hopeful"] = ["inspiring", "happiness", "growth", "resilience", "healing"],
        ["thought"] = ["philosophy", "ethics", "identity", "psychology", "society"],
        ["provoking"] = ["philosophy", "ethics", "identity", "psychology", "society"],
        ["fast"] = ["suspense", "action", "thriller", "mystery"],
        ["paced"] = ["suspense", "action", "thriller", "mystery"],
        ["mystery"] = ["detective", "crime", "investigation", "suspense"],
        ["adventure"] = ["journey", "exploration", "quest", "survival"],
        ["adventurous"] = ["journey", "exploration", "quest", "survival"],
        ["learn"] = ["science", "history", "biography", "education"],
        ["learning"] = ["science", "history", "biography", "education"],
        ["inspiring"] = ["hopeful", "growth", "resilience", "healing"],
        ["romantic"] = ["romance", "love", "relationship"],
        ["funny"] = ["humor", "comedy", "fun"],
        ["scary"] = ["horror", "suspense", "thriller"],
        ["space"] = ["science fiction", "sci-fi", "future", "galaxy"]
    };

    private static readonly HashSet<string> IgnoredTerms = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "and", "for", "i", "in", "me", "of", "or", "the", "to", "want", "with"
    };

    [HttpGet]
    public async Task<ActionResult<BookDiscoveryResponse>> Search(
        [FromQuery] string query,
        CancellationToken cancellationToken)
    {
        var normalizedQuery = string.Join(' ', (query ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (normalizedQuery.Length is < 2 or > 200)
            return BadRequest(new { error = "Enter a theme between 2 and 200 characters." });

        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdValue, out var userId)) return Unauthorized();

        var terms = normalizedQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(term => term.Trim(',', '.', '!', '?', ':', ';', '\''))
            .Where(term => term.Length >= 2 && !IgnoredTerms.Contains(term))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToArray();
        if (terms.Length == 0)
            return BadRequest(new { error = "Add a few descriptive words to search." });

        var now = DateTime.UtcNow;
        var excluded = await db.Loans
            .Where(loan => loan.ReaderId == userId && loan.Status == "Active"
                && loan.ReturnedAt == null && loan.DueAt > now)
            .Select(loan => loan.BookId)
            .Concat(db.ReaderLibraries.Where(item => item.ReaderId == userId).Select(item => item.BookId))
            .Concat(db.ReadingProgressEntries
                .Where(item => item.UserId == userId && item.ProgressPct >= 100)
                .Select(item => item.BookId))
            .ToListAsync(cancellationToken);
        var reader = await db.Readers.FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        var preferredGenres = (reader?.PreferredGenres ?? string.Empty)
            .Split([',', ';', '|'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var relatedTerms = terms
            .Where(RelatedTerms.ContainsKey)
            .SelectMany(term => RelatedTerms[term])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var candidates = await db.Books
            .Include(book => book.Publisher).ThenInclude(publisher => publisher.User)
            .Where(book => book.Status == "Approved" && !excluded.Contains(book.BookId))
            .ToListAsync(cancellationToken);

        var ranked = new List<(Book Book, int Score)>();
        foreach (var book in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!book.HasBorrowableRights) continue;
            var title = book.Title ?? string.Empty;
            var author = book.Author ?? string.Empty;
            var genre = book.Genre ?? string.Empty;
            var description = book.Description ?? string.Empty;
            var relevance = terms.Sum(term =>
                (title.Contains(term, StringComparison.OrdinalIgnoreCase) ? 5 : 0)
                + (genre.Contains(term, StringComparison.OrdinalIgnoreCase) ? 4 : 0)
                + (author.Contains(term, StringComparison.OrdinalIgnoreCase) ? 2 : 0)
                + (description.Contains(term, StringComparison.OrdinalIgnoreCase) ? 1 : 0))
                + relatedTerms.Sum(term =>
                    (title.Contains(term, StringComparison.OrdinalIgnoreCase) ? 2 : 0)
                    + (genre.Contains(term, StringComparison.OrdinalIgnoreCase) ? 3 : 0)
                    + (description.Contains(term, StringComparison.OrdinalIgnoreCase) ? 1 : 0));
            if (relevance > 0)
                ranked.Add((book, relevance + (preferredGenres.Contains(genre.Trim()) ? 3 : 0)));
        }

        var books = new List<BookResponse>();
        foreach (var item in ranked.OrderByDescending(item => item.Score)
            .ThenByDescending(item => item.Book.PublishedAt)
            .ThenBy(item => item.Book.Title)
            .Take(100))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await storage.ExistsAsync(item.Book.BookId, cancellationToken)) continue;
            books.Add(new BookResponse
            {
                BookId = item.Book.BookId,
                Title = item.Book.Title,
                Author = item.Book.Author,
                Genre = item.Book.Genre,
                Description = item.Book.Description,
                ISBN = item.Book.ISBN,
                PublishedAt = item.Book.PublishedAt,
                CoverImageUrl = item.Book.CoverImageUrl,
                Status = item.Book.Status,
                PublisherName = item.Book.Publisher.CompanyName ?? item.Book.Publisher.User.Name,
                RightsType = item.Book.RightsType,
                LicenseName = item.Book.LicenseName,
                RightsEvidenceUrl = item.Book.RightsEvidenceUrl,
                RightsHolderName = item.Book.RightsHolderName
            });
            if (books.Count == 30) break;
        }

        return Ok(new BookDiscoveryResponse(books, "theme", books.Count == 0
            ? "No available books matched that theme. Try a different mood or topic."
            : null));
    }
}

public sealed record BookDiscoveryResponse(
    IReadOnlyList<BookResponse> Books,
    string Mode,
    string? Notice);
