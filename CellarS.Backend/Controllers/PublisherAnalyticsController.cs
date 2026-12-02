using System.Security.Claims;
using CellarS.Backend.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Route("api/publisher/analytics")]
[Authorize(Roles = "Reader,Publisher")]
public sealed class PublisherAnalyticsController(
    AppDbContext db) : ControllerBase
{
    public sealed record BookStats(
        int BookId,
        string Title,
        string Author,
        string? CoverImageUrl,
        string Status,
        int BorrowCount,
        int ActiveLoans,
        int ReaderCount,
        int StudentCount,
        int ClassCount);

    public sealed record Dashboard(
        int TotalBorrows,
        int UniqueReaders,
        int UniqueStudents,
        List<BookStats> Books);

    [HttpGet]
    [ResponseCache(
        NoStore = true,
        Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Get(
        CancellationToken ct)
    {
        var claim =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!int.TryParse(claim, out var publisherId))
            return Unauthorized();

        var validPublisher = await db.Publishers.AnyAsync(
            p => p.UserId == publisherId
                && p.User.IsActive
                && p.User.EmailVerified
                && (p.User.Role.Name == "Publisher"
                    || p.User.Role.Name == "Reader"),
            ct);

        if (!validPublisher)
            return Forbid();

        var now = DateTime.UtcNow;

        var books = await db.Books
            .AsNoTracking()
            .Where(b => b.PublisherId == publisherId)
            .OrderBy(b => b.Title)
            .ThenBy(b => b.BookId)
            .Select(b => new BookStats(
                b.BookId,
                b.Title,
                b.Author,
                b.CoverImageUrl,
                b.Status,
                b.Loans.Count(),
                b.Loans.Count(l =>
                    l.Status == "Active"
                    && l.ReturnedAt == null
                    && l.DueAt > now),
                b.ReadingProgressEntries.Count(p =>
                    p.User.Role.Name == "Reader"),
                b.ReadingProgressEntries.Count(p =>
                    p.User.Role.Name == "Student"),
                b.ClassBooks.Count()))
            .ToListAsync(ct);

        // A person who reads several books counts once
        // in the dashboard's catalog-wide totals.
        var progress = db.ReadingProgressEntries
            .AsNoTracking()
            .Where(p => p.Book.PublisherId == publisherId);

        var readers = await progress
            .Where(p => p.User.Role.Name == "Reader")
            .Select(p => p.UserId)
            .Distinct()
            .CountAsync(ct);

        var students = await progress
            .Where(p => p.User.Role.Name == "Student")
            .Select(p => p.UserId)
            .Distinct()
            .CountAsync(ct);

        return Ok(new Dashboard(
            books.Sum(b => b.BorrowCount),
            readers,
            students,
            books));
    }
}