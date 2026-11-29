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
[Route("api/reader/library")]
[Authorize(Roles = "Reader")]
public sealed class ReaderLibraryController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly BookContentStorage _storage;

    public ReaderLibraryController(
        AppDbContext context,
        BookContentStorage storage)
    {
        _context = context;
        _storage = storage;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<BookResponse>>> GetLibrary()
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(new { error = "Invalid user token." });
        }

        var now = DateTime.UtcNow;
        Response.Headers["X-CellarS-Server-Time-Utc"] = now.ToString("O");
        var loans = await _context.Loans
            .Where(loan => loan.ReaderId == userId
                && loan.Status == "Active"
                && loan.ReturnedAt == null
                && loan.DueAt > now
                && loan.Book.Status == "Approved")
            .OrderBy(loan => loan.DueAt)
            .Select(loan => new BookResponse
            {
                BookId = loan.Book.BookId,
                Title = loan.Book.Title,
                Author = loan.Book.Author,
                Genre = loan.Book.Genre,
                Description = loan.Book.Description,
                ISBN = loan.Book.ISBN,
                PublishedAt = loan.Book.PublishedAt,
                CoverImageUrl = loan.Book.CoverImageUrl,
                Status = loan.Book.Status,
                PublisherName = loan.Book.Publisher.CompanyName ?? loan.Book.Publisher.User.Name,
                RightsType = loan.Book.RightsType,
                LicenseName = loan.Book.LicenseName,
                RightsEvidenceUrl = loan.Book.RightsEvidenceUrl,
                LoanBorrowedAt = loan.BorrowedAt,
                LoanDueAt = loan.DueAt,
                LoanStatus = loan.Status,
                LoanRenewalCount = loan.RenewalCount
            })
            .ToListAsync();

        var availableBooks = new List<BookResponse>();

        foreach (var book in loans)
        {
            if (BookRightsPolicy.IsBorrowable(
                    book.RightsType,
                    book.LicenseName,
                    book.RightsEvidenceUrl)
                && await _storage.ExistsAsync(
                    book.BookId,
                    HttpContext.RequestAborted))
            {
                availableBooks.Add(book);
            }
        }

        return Ok(availableBooks);
    }

    [HttpPost("{bookId:int}")]
    public async Task<IActionResult> BorrowBook(int bookId, [FromQuery] DateTimeOffset? dueAt = null)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(new { error = "Invalid user token." });
        }

        var reader = await _context.Readers.FirstOrDefaultAsync(item => item.UserId == userId);
        if (reader == null)
        {
            return Forbid();
        }

        var book = await _context.Books.FirstOrDefaultAsync(item => item.BookId == bookId
            && item.Status == "Approved");
        if (book == null || !book.HasBorrowableRights)
        {
            return NotFound(new { error = "This book is not approved for borrowing or its rights are not documented." });
        }

        var now = DateTime.UtcNow;
        var defaultLoanDays = Math.Clamp(reader.DefaultLoanDays, 1, 90);
        var requestedDueAt = dueAt?.UtcDateTime ?? now.AddDays(defaultLoanDays);
        if (requestedDueAt <= now || requestedDueAt > now.AddDays(90))
        {
            return BadRequest(new
            {
                error = "Choose a return time after now and no more than 90 days from borrowing."
            });
        }

        if (!await _storage.ExistsAsync(
                bookId,
                HttpContext.RequestAborted))
        {
            return Conflict(new
            {
                error = "The publisher has not uploaded the reader-ready PDF yet."
            });
        }

        var previousLoans = await _context.Loans
            .Where(loan => loan.ReaderId == userId && loan.BookId == bookId
                && loan.Status == "Active" && loan.ReturnedAt == null)
            .ToListAsync();
        var activeLoan = previousLoans.FirstOrDefault(loan => loan.DueAt > now);
        if (activeLoan != null)
        {
            return Ok(new { message = "You already borrowed this book.", dueAt = activeLoan.DueAt });
        }

        foreach (var expiredLoan in previousLoans)
        {
            expiredLoan.Status = "Expired";
        }

        var activeLoanCount = await _context.Loans.CountAsync(loan => loan.ReaderId == userId
            && loan.Status == "Active" && loan.ReturnedAt == null && loan.DueAt > now);
        var loanLimit = Math.Clamp(reader.MaxLoans, 1, 50);
        if (activeLoanCount >= loanLimit)
        {
            return Conflict(new { error = $"You have reached your limit of {loanLimit} active loans." });
        }

        var loanDays = Math.Max(1, (int)Math.Ceiling((requestedDueAt - now).TotalDays));
        _context.Loans.Add(new Loan
        {
            ReaderId = userId,
            BookId = bookId,
            BorrowedAt = now,
            DueAt = requestedDueAt,
            Status = "Active"
        });

        var libraryEntry = await _context.ReaderLibraries
            .FirstOrDefaultAsync(entry => entry.ReaderId == userId && entry.BookId == bookId);
        if (libraryEntry == null)
        {
            _context.ReaderLibraries.Add(new ReaderLibrary
            {
                ReaderId = userId,
                BookId = bookId,
                AddedAt = now,
                Source = "Borrowed"
            });
        }
        else
        {
            libraryEntry.AddedAt = now;
            libraryEntry.Source = "Borrowed";
        }

        await _context.SaveChangesAsync();
        return Ok(new { message = "Book borrowed.", borrowedAt = now, dueAt = requestedDueAt, loanDays });
    }

    [HttpDelete("{bookId:int}")]
    public async Task<IActionResult> ReturnBook(int bookId)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(new { error = "Invalid user token." });
        }

        var loan = await _context.Loans
            .Where(item => item.ReaderId == userId && item.BookId == bookId
                && item.Status == "Active" && item.ReturnedAt == null)
            .OrderByDescending(item => item.BorrowedAt)
            .FirstOrDefaultAsync();
        if (loan == null)
        {
            return NotFound(new { error = "There is no active or expired loan to return." });
        }

        loan.Status = "Returned";
        loan.ReturnedAt = DateTime.UtcNow;
        var libraryEntry = await _context.ReaderLibraries
            .FirstOrDefaultAsync(item => item.ReaderId == userId && item.BookId == bookId);
        if (libraryEntry != null)
        {
            _context.ReaderLibraries.Remove(libraryEntry);
        }

        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{bookId:int}/extend")]
    public async Task<IActionResult> ExtendLoan(int bookId)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized(new { error = "Invalid user token." });

        var loan = await _context.Loans
            .Include(item => item.Reader)
            .Include(item => item.Book)
            .Where(item => item.ReaderId == userId && item.BookId == bookId
                && item.Status == "Active" && item.ReturnedAt == null)
            .OrderByDescending(item => item.BorrowedAt)
            .FirstOrDefaultAsync();
        if (loan is null || loan.DueAt <= DateTime.UtcNow)
            return NotFound(new { error = "There is no active, unexpired loan to extend." });
        if (loan.Book.Status != "Approved" || !loan.Book.HasBorrowableRights
            || !await _storage.ExistsAsync(bookId, HttpContext.RequestAborted))
            return Conflict(new { error = "This book is no longer available for renewal." });
        if (loan.RenewalCount >= 1)
            return Conflict(new { error = "This loan has already been extended." });

        var maximumDueAt = loan.BorrowedAt.AddDays(90);
        if (loan.DueAt >= maximumDueAt)
            return Conflict(new { error = "This loan is already at its 90-day limit." });

        var extensionDays = Math.Clamp(loan.Reader.DefaultLoanDays, 1, 90);
        var extendedDueAt = loan.DueAt.AddDays(extensionDays);
        if (extendedDueAt > maximumDueAt) extendedDueAt = maximumDueAt;
        var updatedRows = await _context.Loans
            .Where(item => item.LoanId == loan.LoanId
                && item.Status == "Active" && item.ReturnedAt == null
                && item.DueAt > DateTime.UtcNow && item.RenewalCount == 0)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(item => item.DueAt, extendedDueAt)
                .SetProperty(item => item.RenewalCount, item => item.RenewalCount + 1));
        if (updatedRows != 1)
            return Conflict(new { error = "This loan has already been extended or is no longer active." });

        return Ok(new { message = "Loan extended. Your offline reading access is renewed through the new due date.", dueAt = extendedDueAt, renewalCount = 1 });
    }

    private bool TryGetUserId(out int userId)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(subject, out userId);
    }
}
