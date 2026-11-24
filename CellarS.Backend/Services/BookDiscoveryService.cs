using System.Text.RegularExpressions;
using CellarS.Backend.Models;
using CellarS.Backend.Models.DTO;

namespace CellarS.Backend.Services;

public sealed record DiscoveryResponse(
    List<BookResponse> Books,
    string Mode,
    string? Notice);

public sealed class BookDiscoveryService(
    AvailableBookCatalog catalog,
    OpenAiBookEmbeddings embeddings,
    ILogger<BookDiscoveryService> logger)
{
    private static string Cut(string? text, int length) =>
        string.IsNullOrWhiteSpace(text)
            ? ""
            : text[..Math.Min(text.Length, length)];

    private static string Description(Book b) =>
        $"Title: {Cut(b.Title, 200)}\n" +
        $"Author: {Cut(b.Author, 200)}\n" +
        $"Genre: {Cut(b.Genre, 100)}\n" +
        $"Description: {Cut(b.Description, 1800)}";

    private static readonly HashSet<string> StopWords =
        "a an the and or of to for in on with about me find books book something"
            .Split(' ')
            .ToHashSet();

    private static double Keyword(Book b, string query)
    {
        var terms = Regex.Matches(
                query.ToLowerInvariant(),
                @"[\p{L}\p{N}]+")
            .Select(m => m.Value)
            .Where(t => !StopWords.Contains(t))
            .Distinct()
            .ToArray();

        double score = string.Equals(
            b.Title.Trim(),
            query.Trim(),
            StringComparison.OrdinalIgnoreCase)
            ? 20
            : 0;

        foreach (var term in terms)
        {
            if (b.Title.Contains(term, StringComparison.OrdinalIgnoreCase))
                score += 4;

            if (b.Author.Contains(term, StringComparison.OrdinalIgnoreCase))
                score += 3;

            if (b.Genre.Contains(term, StringComparison.OrdinalIgnoreCase))
                score += 2;

            if (b.Description?.Contains(
                term,
                StringComparison.OrdinalIgnoreCase) == true)
            {
                score += 1;
            }
        }

        return score;
    }

    public async Task<DiscoveryResponse?> FindAsync(
        string? query,
        int? bookId,
        CancellationToken ct)
    {
        var books = await catalog.LoadAsync(ct);

        var source = bookId.HasValue
            ? books.FirstOrDefault(b => b.BookId == bookId)
            : null;

        if (bookId.HasValue && source == null)
        {
            return null;
        }

        var candidates = books
            .Where(b => b.BookId != bookId)
            .ToList();

        if (candidates.Count == 0)
        {
            return new(
                [],
                source == null ? "hybrid" : "similar",
                null);
        }

        var keyword = source == null
            ? candidates
                .Select(b => (Book: b, Score: Keyword(b, query!)))
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Book.BookId)
                .Take(50)
                .Select(x => x.Book)
                .ToList()
            : [];

        try
        {
            var input = source == null
                ? query!
                : Description(source);

            var vectors = await embeddings.GetAsync(
                new[] { input }
                    .Concat(candidates.Select(Description))
                    .ToArray(),
                ct);

            var semantic = candidates
                .Select((book, i) => (
                    Book: book,
                    Score: vectors[0]
                        .Zip(
                            vectors[i + 1],
                            (a, b) => (double)a * b)
                        .Sum()))
                // Starting similarity cutoff; tune with real catalog queries.
                .Where(x => x.Score >= 0.25)
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Book.BookId)
                .Take(50)
                .Select(x => x.Book)
                .ToList();

            // Combine rankings rather than incompatible raw score scales.
            var scores = new Dictionary<int, double>();

            void AddRanks(List<Book> ranked)
            {
                for (int i = 0; i < ranked.Count; i++)
                {
                    scores[ranked[i].BookId] =
                        scores.GetValueOrDefault(ranked[i].BookId)
                        + 1.0 / (60 + i + 1);
                }
            }

            AddRanks(semantic);
            AddRanks(keyword);

            var result = candidates
                .Where(b => scores.ContainsKey(b.BookId))
                .OrderByDescending(b => scores[b.BookId])
                .ThenBy(b => b.BookId)
                .Take(12)
                .Select(AvailableBookCatalog.Map)
                .ToList();

            return new(
                result,
                source == null ? "hybrid" : "similar",
                null);
        }
        catch (EmbeddingUnavailableException ex)
            when (source == null)
        {
            logger.LogWarning(
                "Semantic search unavailable: {Reason}",
                ex.Message);

            return new(
                keyword.Take(12)
                    .Select(AvailableBookCatalog.Map)
                    .ToList(),
                "keyword",
                "AI search is unavailable right now. Showing keyword matches only.");
        }
    }
}