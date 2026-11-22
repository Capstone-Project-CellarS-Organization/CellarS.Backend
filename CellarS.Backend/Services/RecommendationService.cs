using System.Data;
using System.Text.Json;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Models.DTO;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Services;

public sealed class RecommendationService(
    AppDbContext db,
    AvailableBookCatalog catalog)
{
    private static string Key(string? value) =>
        value?.Trim().ToUpperInvariant() ?? "";

    private static double Age(DateTime date, DateTime now) =>
        Math.Max(0, (now - date).TotalDays);

    private sealed record Signal(
        string Genre,
        string Author,
        DateTime Date);

    private sealed record Ranked(
        Book Book,
        double Score,
        string Reason);

    public async Task<RecommendationFeed> GetAsync(
        int userId,
        int limit,
        CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, 20);
        var now = DateTime.UtcNow;

        var available = await catalog.LoadAsync(ct);

        var loans = await db.Loans.AsNoTracking()
            .Where(l => l.ReaderId == userId && l.BorrowedAt <= now)
            .Select(l => new
            {
                l.BookId,
                l.BorrowedAt,
                l.DueAt,
                l.ReturnedAt,
                l.Status,
                l.Book.Genre,
                l.Book.Author
            })
            .ToListAsync(ct);

        var active = loans
            .Where(l =>
                l.Status == "Active" &&
                l.ReturnedAt == null &&
                l.DueAt > now)
            .Select(l => l.BookId)
            .ToHashSet();

        var previous = loans
            .Select(l => l.BookId)
            .ToHashSet();

        // Repeated borrowing of one book contributes only once.
        var history = loans
            .GroupBy(l => l.BookId)
            .Select(g => g.OrderByDescending(l => l.BorrowedAt).First())
            .Select(l => new Signal(l.Genre, l.Author, l.BorrowedAt))
            .ToList();

        var genres = Affinity(history, s => s.Genre, now);
        var authors = Affinity(history, s => s.Author, now);

        var preferences = await db.Readers
            .Where(r => r.UserId == userId)
            .Select(r => r.PreferredGenres)
            .SingleOrDefaultAsync(ct);

        var preferred = ParseGenres(preferences);

        foreach (var genre in preferred)
        {
            genres[genre] = 1;
        }

        var personalized = genres.Count > 0 || authors.Count > 0;

        var dismissed = (await db.Recommendations.AsNoTracking()
            .Where(r => r.UserId == userId && r.IsDismissed)
            .Select(r => r.BookId)
            .ToListAsync(ct))
            .ToHashSet();

        var since = now.AddDays(-30);

        // Count distinct other readers, not the number of repeated loans.
        var counts = await db.Loans.AsNoTracking()
            .Where(l =>
                l.ReaderId != userId &&
                l.BorrowedAt >= since &&
                l.BorrowedAt <= now)
            .Select(l => new { l.BookId, l.ReaderId })
            .Distinct()
            .GroupBy(l => l.BookId)
            .Select(g => new { BookId = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var popularity = counts.ToDictionary(x => x.BookId, x => x.Count);

        var candidates = available
            .Where(b =>
                !active.Contains(b.BookId) &&
                !dismissed.Contains(b.BookId))
            .ToList();

        var maxPopularity = candidates
            .Select(b => popularity.GetValueOrDefault(b.BookId))
            .DefaultIfEmpty(0)
            .Max();

        var ranked = candidates.Select(book =>
        {
            var genre = genres.GetValueOrDefault(Key(book.Genre));
            var author = authors.GetValueOrDefault(Key(book.Author));
            var readers = popularity.GetValueOrDefault(book.BookId);

            var popular = maxPopularity == 0
                ? 0
                : Math.Log(1 + readers) / Math.Log(1 + maxPopularity);

            var fresh = book.ApprovedAt is { } date
                ? Math.Pow(0.5, Age(date, now) / 30)
                : 0;

            var score = personalized
                ? 0.55 * genre + 0.25 * author + 0.15 * popular + 0.05 * fresh
                : 0.75 * popular + 0.25 * fresh;

            // Prefer discovering another book over borrowing the same one again.
            if (previous.Contains(book.BookId))
            {
                score *= 0.35;
            }

            var reason = genre > 0 && 0.55 * genre >= 0.25 * author
                ? (preferred.Contains(Key(book.Genre))
                    ? $"Matches your preferred genre: {book.Genre}."
                    : $"Because you’ve borrowed {book.Genre} books.")
                : author > 0
                    ? "More from an author you’ve borrowed."
                : readers > 0
                    ? "Popular with other readers this month."
                : book.ApprovedAt is { } added && Age(added, now) <= 30
                    ? "Recently added to the catalog."
                    : "Available in your catalog.";

            return new Ranked(book, score, reason);
        })
        .OrderByDescending(x => x.Score)
        .ThenBy(x => x.Book.BookId)
        .ToList();

        var picks = new List<Ranked>();

        foreach (var item in ranked)
        {
            if (picks.Count == limit)
            {
                break;
            }

            bool authorFull =
                Key(item.Book.Author) != "" &&
                picks.Count(p =>
                    Key(p.Book.Author) == Key(item.Book.Author)) >= 2;

            bool genreFull =
                Key(item.Book.Genre) != "" &&
                picks.Count(p =>
                    Key(p.Book.Genre) == Key(item.Book.Genre)) >= 3;

            if (!authorFull && !genreFull)
            {
                picks.Add(item);
            }
        }

        // Relax diversity limits when the available catalog is small.
        picks.AddRange(
            ranked.Except(picks).Take(limit - picks.Count));

        return new RecommendationFeed(
            picks.Select(p => new RecommendationItem(
                AvailableBookCatalog.Map(p.Book),
                p.Reason))
                .ToList(),

            candidates
                .Where(b => popularity.GetValueOrDefault(b.BookId) > 0)
                .OrderByDescending(b => popularity[b.BookId])
                .ThenBy(b => b.BookId)
                .Take(limit)
                .Select(AvailableBookCatalog.Map)
                .ToList(),

            candidates
                .Where(b => b.ApprovedAt != null)
                .OrderByDescending(b => b.ApprovedAt)
                .ThenBy(b => b.BookId)
                .Take(limit)
                .Select(AvailableBookCatalog.Map)
                .ToList(),

            personalized);
    }

    public async Task DismissAsync(
        int userId,
        int bookId,
        CancellationToken ct)
    {
        // Prevent concurrent requests from creating duplicate dismissals.
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();

            await using var tx = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                ct);

            var rows = await db.Recommendations
                .Where(r => r.UserId == userId && r.BookId == bookId)
                .ToListAsync(ct);

            if (rows.Count == 0)
            {
                var row = new Recommendation
                {
                    UserId = userId,
                    BookId = bookId,
                    RecommendedAt = DateTime.UtcNow
                };

                db.Recommendations.Add(row);
                rows.Add(row);
            }

            foreach (var row in rows)
            {
                row.IsDismissed = true;
                row.IsSeen = true;
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        });
    }

    private static Dictionary<string, double> Affinity(
        List<Signal> history,
        Func<Signal, string> field,
        DateTime now)
    {
        var values = history
            .Where(s => Key(field(s)) != "")
            .GroupBy(s => Key(field(s)))
            .ToDictionary(
                g => g.Key,
                g => g.Sum(s => Math.Pow(0.5, Age(s.Date, now) / 90)));

        var maximum = values.Values.DefaultIfEmpty(0).Max();

        return values.ToDictionary(
            p => p.Key,
            p => maximum > 0 ? p.Value / maximum : 0);
    }

    private static HashSet<string> ParseGenres(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        IEnumerable<string> items;

        try
        {
            items = value.TrimStart().StartsWith('[')
                ? JsonSerializer.Deserialize<string[]>(value) ?? []
                : value.Split([',', ';']);
        }
        catch (JsonException)
        {
            return [];
        }

        return items
            .Select(Key)
            .Where(s => s != "")
            .ToHashSet();
    }
}