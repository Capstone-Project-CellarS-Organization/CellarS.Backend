using System.IdentityModel.Tokens.Jwt;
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
[Route("api/readers/me/discovery")]
[Authorize(Roles = "Reader")]
public sealed class ReaderDiscoveryController(AppDbContext db, BookContentStorage storage) : ControllerBase
{
    private static readonly string[] LearningTerms =
    [
        "learn", "learning", "science", "history", "biography", "education",
        "technology", "psychology", "nature", "health", "skills", "research"
    ];

    [HttpGet]
    public async Task<ActionResult<IEnumerable<BookResponse>>> Get(
        [FromQuery] string mode = "personalized",
        CancellationToken cancellationToken = default)
    {
        mode = mode.Trim().ToLowerInvariant();
        if (mode is not ("personalized" or "broaden" or "learning"))
            return BadRequest(new { error = "Choose personalized, broaden, or learning recommendations." });

        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(subject, out var userId)) return Unauthorized();

        var reader = await db.Readers.FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        if (reader is null) return Unauthorized();

        var preferredGenres = ParseGenres(reader.PreferredGenres);
        var historyGenres = await db.ReadingProgressEntries
            .Where(item => item.UserId == userId)
            .Join(db.Books, progress => progress.BookId, book => book.BookId, (_, book) => book.Genre)
            .ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var excludedBookIds = await db.Loans
            .Where(item => item.ReaderId == userId && item.Status == "Active"
                && item.ReturnedAt == null && item.DueAt > now)
            .Select(item => item.BookId)
            .ToListAsync(cancellationToken);
        var libraryBookIds = await db.ReaderLibraries
            .Where(item => item.ReaderId == userId)
            .Select(item => item.BookId)
            .ToListAsync(cancellationToken);
        excludedBookIds.AddRange(libraryBookIds);
        var readingListGenres = await db.Books
            .Where(book => excludedBookIds.Contains(book.BookId))
            .Select(book => book.Genre)
            .Distinct()
            .ToListAsync(cancellationToken);
        // A borrowed or saved book is a taste signal even before reading progress is recorded.
        var activityGenres = historyGenres.Concat(readingListGenres)
            .Where(genre => !string.IsNullOrWhiteSpace(genre))
            .Select(genre => genre.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var completedBookIds = await db.ReadingProgressEntries
            .Where(item => item.UserId == userId && item.ProgressPct >= 100)
            .Select(item => item.BookId)
            .Distinct()
            .ToListAsync(cancellationToken);
        excludedBookIds.AddRange(completedBookIds);

        var excluded = excludedBookIds.ToHashSet();
        var books = await db.Books.Include(item => item.Publisher).ThenInclude(item => item.User)
            .Where(item => item.Status == "Approved")
            .ToListAsync(cancellationToken);

        var familiarGenres = ParseGenres(reader.PreferredGenres);
        familiarGenres.UnionWith(activityGenres);
        var candidates = new List<(Book Book, int Score)>();
        foreach (var book in books)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (excluded.Contains(book.BookId) || !book.HasBorrowableRights
                || !await storage.ExistsAsync(book.BookId, cancellationToken)) continue;
            var genre = book.Genre.Trim();
            var isFamiliar = familiarGenres.Contains(genre);
            var score = mode switch
            {
                "broaden" => isFamiliar ? 0 : 10,
                "learning" => LearningScore(book),
                _ => preferredGenres.Contains(genre) ? 10 : 0
            };
            if (mode == "learning" && score == 0) continue;
            if (mode == "personalized" && activityGenres.Contains(genre))
                score += 3;
            if (mode == "learning" && preferredGenres.Contains(genre))
                score += 2;
            candidates.Add((book, score));
        }

        var ranked = candidates.OrderByDescending(item => item.Score)
            .ThenByDescending(item => item.Book.PublishedAt)
            .ThenBy(item => item.Book.Title)
            .ToList();

        if (mode == "broaden")
        {
            var firstByGenre = ranked
                .GroupBy(item => item.Book.Genre.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
            var selectedIds = firstByGenre.Select(item => item.Book.BookId).ToHashSet();
            ranked = firstByGenre
                .Concat(ranked.Where(item => !selectedIds.Contains(item.Book.BookId)))
                .ToList();
        }

        return Ok(ranked.Take(30)
            .Select(item => new BookResponse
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
            }).ToList());
    }

    private static int LearningScore(Book book)
    {
        var searchable = $"{book.Title} {book.Genre} {book.Description}";
        return LearningTerms.Count(term => searchable.Contains(term, StringComparison.OrdinalIgnoreCase)) * 3;
    }

    private static HashSet<string> ParseGenres(string? value) => (value ?? string.Empty)
        .Split([',', ';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(item => item.Length > 0)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
