using System.Collections.Concurrent;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Models.DTO;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Services;

public sealed class AvailableBookCatalog(
    AppDbContext db,
    BookContentStorage storage)
{
    public async Task<List<Book>> LoadAsync(CancellationToken ct)
    {
        var books = await db.Books.AsNoTracking()
            .Include(b => b.Publisher)
            .ThenInclude(p => p.User)
            .Where(b => b.Status == "Approved")
            .ToListAsync(ct);

        var available = new ConcurrentBag<Book>();

        await Parallel.ForEachAsync(
            books.Where(b => b.HasBorrowableRights),
            new ParallelOptions
            {
                MaxDegreeOfParallelism = 4,
                CancellationToken = ct
            },
            async (book, token) =>
            {
                if (await storage.ExistsAsync(book.BookId, token))
                {
                    available.Add(book);
                }
            });

        return available.OrderBy(b => b.BookId).ToList();
    }

    public static BookResponse Map(Book b) => new()
    {
        BookId = b.BookId,
        Title = b.Title,
        Author = b.Author,
        Genre = b.Genre,
        Description = b.Description,
        ISBN = b.ISBN,
        PublishedAt = b.PublishedAt,
        CoverImageUrl = b.CoverImageUrl,
        Status = b.Status,
        PublisherName = b.Publisher.CompanyName ?? b.Publisher.User.Name,
        RightsType = b.RightsType,
        LicenseName = b.LicenseName,
        RightsEvidenceUrl = b.RightsEvidenceUrl,
        RightsHolderName = b.RightsHolderName
    };
}