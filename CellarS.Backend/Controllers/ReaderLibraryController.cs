using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Models.DTO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Route("api/reader/library")]
[Authorize(Roles = "Reader")]
public sealed class ReaderLibraryController : ControllerBase
{
    private readonly AppDbContext _context;

    public ReaderLibraryController(AppDbContext context) => _context = context;

    [HttpGet]
    public async Task<ActionResult<IEnumerable<BookResponse>>> GetLibrary()
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(new { error = "Invalid user token." });
        }

        var books = await _context.ReaderLibraries
            .Where(entry => entry.ReaderId == userId)
            .OrderByDescending(entry => entry.AddedAt)
            .Select(entry => entry.Book)
            .Include(book => book.Publisher)
            .ThenInclude(publisher => publisher.User)
            .Select(book => new BookResponse
            {
                BookId = book.BookId,
                Title = book.Title,
                Author = book.Author,
                Genre = book.Genre,
                Description = book.Description,
                ISBN = book.ISBN,
                PublishedAt = book.PublishedAt,
                CoverImageUrl = book.CoverImageUrl,
                Status = book.Status,
                PublisherName = book.Publisher.CompanyName ?? book.Publisher.User.Name
            })
            .ToListAsync();

        return Ok(books);
    }

    [HttpPost("{bookId:int}")]
    public async Task<IActionResult> AddBook(int bookId)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(new { error = "Invalid user token." });
        }

        var readerExists = await _context.Readers.AnyAsync(reader => reader.UserId == userId);
        if (!readerExists)
        {
            return Forbid();
        }

        var bookExists = await _context.Books.AnyAsync(book => book.BookId == bookId && book.Status == "Approved");
        if (!bookExists)
        {
            return NotFound(new { error = "Approved book not found." });
        }

        var alreadyAdded = await _context.ReaderLibraries.AnyAsync(entry => entry.ReaderId == userId && entry.BookId == bookId);
        if (!alreadyAdded)
        {
            _context.ReaderLibraries.Add(new ReaderLibrary
            {
                ReaderId = userId,
                BookId = bookId,
                AddedAt = DateTime.UtcNow,
                Source = "Manual"
            });
            await _context.SaveChangesAsync();
        }

        return Ok(new { message = "Book added to your library." });
    }

    [HttpDelete("{bookId:int}")]
    public async Task<IActionResult> RemoveBook(int bookId)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(new { error = "Invalid user token." });
        }

        var entry = await _context.ReaderLibraries
            .FirstOrDefaultAsync(item => item.ReaderId == userId && item.BookId == bookId);
        if (entry == null)
        {
            return NotFound(new { error = "Book is not in your library." });
        }

        _context.ReaderLibraries.Remove(entry);
        await _context.SaveChangesAsync();
        return NoContent();
    }

    private bool TryGetUserId(out int userId)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(subject, out userId);
    }
}
