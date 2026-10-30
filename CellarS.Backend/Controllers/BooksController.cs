using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Models.DTO;
using CellarS.Backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class BooksController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly BookContentStorage _storage;

        public BooksController(
            AppDbContext context,
            BookContentStorage storage)
        {
            _context = context;
            _storage = storage;
        }

        // Helper to get current UserId from JWT
        private int GetCurrentUserId()
        {
            var sub = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (sub == null)
            {
                throw new InvalidOperationException("User ID not found in token.");
            }

            return int.Parse(sub);
        }
        
        [HttpPost]
        [Authorize(Roles = "Reader,Publisher")]
        public async Task<ActionResult<BookResponse>> CreateBook([FromBody] CreateBookRequest request)
        {
            if (!request.RightsConfirmed
                || string.IsNullOrWhiteSpace(request.RightsHolderName)
                || !BookRightsPolicy.IsBorrowable(request.RightsType, request.LicenseName, request.RightsEvidenceUrl))
            {
                return BadRequest(new { error = "Name the rights holder, choose Public Domain or Open License, provide an HTTPS source or license URL, and confirm you can distribute this book." });
            }

            var userId = GetCurrentUserId();

            // Verify that the user is actually a publisher
            var publisher = await GetOrCreatePublisherProfileAsync(userId);

            if (publisher == null)
            {
                return Forbid("You are not registerd as a publisher.");
            }

            var book = new Book
            {
                Title = request.Title,
                Author = request.Author,
                Genre = request.Genre,
                Description = request.Description,
                ISBN = request.ISBN,
                PublishedAt = request.PublishedAt,
                CoverImageUrl = request.CoverImageUrl,
                RightsType = request.RightsType,
                LicenseName = request.LicenseName,
                RightsEvidenceUrl = request.RightsEvidenceUrl,
                RightsHolderName = request.RightsHolderName.Trim(),
                RightsConfirmedAt = DateTime.UtcNow,
                Status = "Pending",
                PublisherId = publisher.UserId,
                ApprovedAt = null,
                ApprovedById = null,
                RejectedReason = null
            };

            _context.Books.Add(book);
            await _context.SaveChangesAsync();

            var response = new BookResponse
            {
                BookId = book.BookId,
                Title = book.Title,
                Author = book.Author,
                Genre = book.Genre,
                Description = book.Description,
                ISBN = book.ISBN,
                PublishedAt = book.PublishedAt,
                CoverImageUrl = book.CoverImageUrl,
                RightsType = book.RightsType,
                LicenseName = book.LicenseName,
                RightsEvidenceUrl = book.RightsEvidenceUrl,
                RightsHolderName = book.RightsHolderName,
                Status = book.Status,
                PublisherName = publisher.CompanyName ?? publisher.User.Name
            };

            return CreatedAtAction(nameof(GetBookById), new { id = book.BookId }, response);
        }

        [HttpPut("{id:int}/rights")]
        [Authorize(Roles = "Reader,Publisher")]
        public async Task<IActionResult> UpdateBookRights(int id, [FromBody] UpdateBookRightsRequest request)
        {
            if (!request.RightsConfirmed
                || string.IsNullOrWhiteSpace(request.RightsHolderName)
                || !BookRightsPolicy.IsBorrowable(request.RightsType, request.LicenseName, request.RightsEvidenceUrl))
            {
                return BadRequest(new { error = "Name the rights holder, choose Public Domain or Open License, provide an HTTPS source or license URL, and confirm you can distribute this book." });
            }

            var userId = GetCurrentUserId();
            var book = await _context.Books.FirstOrDefaultAsync(item => item.BookId == id && item.PublisherId == userId);
            if (book == null)
            {
                return NotFound(new { error = "Book not found for this publisher." });
            }

            book.RightsType = request.RightsType;
            book.LicenseName = request.LicenseName;
            book.RightsEvidenceUrl = request.RightsEvidenceUrl;
            book.RightsHolderName = request.RightsHolderName.Trim();
            book.RightsConfirmedAt = DateTime.UtcNow;
            book.Status = "Pending";
            book.ApprovedAt = null;
            book.ApprovedById = null;
            book.RejectedReason = null;

            var activeLoans = await _context.Loans
                .Where(loan => loan.BookId == id && loan.Status == "Active" && loan.ReturnedAt == null)
                .ToListAsync();
            foreach (var loan in activeLoans)
            {
                loan.Status = "Expired";
            }

            var libraryEntries = await _context.ReaderLibraries.Where(entry => entry.BookId == id).ToListAsync();
            _context.ReaderLibraries.RemoveRange(libraryEntries);
            await _context.SaveChangesAsync();
            return Ok(new { message = "Rights information updated. The book is pending review before it can be borrowed again." });
        }

        // Admin: Approve a book
        [HttpPost("{id:int}/approve")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> ApproveBook(int id, [FromBody] ApproveBookRequest request)
        {
            var adminUserId = GetCurrentUserId();

            var admin = await _context.Admins.FirstOrDefaultAsync(a => a.UserId == adminUserId);
            if (admin == null)
            {
                return Forbid("You are not registered as an admin.");
            }

            var book = await _context.Books.FirstOrDefaultAsync(b => b.BookId == id);
            if (book == null)
            {
                return NotFound("Book not found.");
            }

            if (book.Status != "Pending")
                return Conflict(new { error = "Only pending submissions can be approved." });
            if (!request.RightsReviewed || string.IsNullOrWhiteSpace(book.RightsHolderName)
                || book.RightsConfirmedAt == null)
                return BadRequest(new { error = "Review the rights evidence and confirm the named rights holder before approval." });

            if (!book.HasBorrowableRights)
            {
                return BadRequest(new { error = "This book cannot be approved until its public-domain or open-license evidence is complete." });
            }

            if (!await _storage.ExistsAsync(
                    book.BookId,
                    HttpContext.RequestAborted))
            {
                return BadRequest(new
                {
                    error = "Upload the reader-ready PDF before approving this book."
                });
            }

            book.Status = "Approved";
            book.ApprovedAt = DateTime.UtcNow;
            book.ApprovedById = admin.UserId;
            book.RejectedReason = null;

            _context.BookApprovalHistories.Add(new BookApprovalHistory
            {
                BookId = book.BookId,
                AdminId = admin.UserId,
                Action = "Approved",
                Reason = request.Note,
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            return Ok(new { Message = "Book approved." });
        }

        // Admin: Reject a book
        [HttpPost("{id:int}/reject")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> RejectBook(int id, [FromBody] RejectBookRequest request)
        {
            var adminUserId = GetCurrentUserId();

            var admin = await _context.Admins.FirstOrDefaultAsync(a => a.UserId == adminUserId);
            if (admin == null)
            {
                return Forbid("You are not registered as an admin.");
            }

            var book = await _context.Books.FirstOrDefaultAsync(b => b.BookId == id);
            if (book == null)
            {
                return NotFound("Book not found.");
            }

            book.Status = "Rejected";
            book.ApprovedAt = null;
            book.ApprovedById = admin.UserId;
            book.RejectedReason = request.Reason;

            _context.BookApprovalHistories.Add(new BookApprovalHistory
            {
                BookId = book.BookId,
                AdminId = admin.UserId,
                Action = "Rejected",
                Reason = request.Reason,
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            return Ok(new { Message = "Book rejected." });
        }

        // Publisher get uloaded books
        [HttpGet("/api/publisher/books")]
        [Authorize(Roles = "Reader,Publisher")]
        public async Task<ActionResult<IEnumerable<BookResponse>>> GetPublisherBooks()
        {
            var userId = GetCurrentUserId();

            var publisher = await _context.Publishers
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.UserId == userId);
            if (publisher == null) return Ok(Array.Empty<BookResponse>());

            var books = await _context.Books
                .Include(b => b.Publisher)
                .Where(b => b.PublisherId == publisher.UserId)
                .ToListAsync();

            var result = books.Select(book => new BookResponse
            {
                BookId = book.BookId,
                Title = book.Title,
                Author = book.Author,
                Genre = book.Genre,
                Description = book.Description,
                ISBN = book.ISBN,
                PublishedAt = book.PublishedAt,
                CoverImageUrl = book.CoverImageUrl,
                RightsType = book.RightsType,
                LicenseName = book.LicenseName,
                RightsEvidenceUrl = book.RightsEvidenceUrl,
                Status = book.Status,
                PublisherName = publisher.CompanyName ?? publisher.User.Name
            });

            return Ok(result);
        }

        private async Task<Publisher?> GetOrCreatePublisherProfileAsync(int userId)
        {
            var publisher = await _context.Publishers
                .Include(profile => profile.User)
                .FirstOrDefaultAsync(profile => profile.UserId == userId);
            if (publisher != null) return publisher;

            var user = await _context.Users
                .Include(account => account.Role)
                .FirstOrDefaultAsync(account => account.UserId == userId && account.IsActive);
            if (user == null || (user.Role.Name != "Reader" && user.Role.Name != "Publisher"))
                return null;

            publisher = new Publisher { UserId = userId, User = user };
            _context.Publishers.Add(publisher);
            try
            {
                await _context.SaveChangesAsync();
                return publisher;
            }
            catch (DbUpdateException)
            {
                // Another request may have provisioned the profile at the same time.
                _context.Entry(publisher).State = EntityState.Detached;
                var concurrentlyCreated = await _context.Publishers
                    .Include(profile => profile.User)
                    .FirstOrDefaultAsync(profile => profile.UserId == userId);
                if (concurrentlyCreated != null) return concurrentlyCreated;
                throw;
            }
        }
        
        // Get a single book if approved
        [HttpGet("{id:int}")]
        [AllowAnonymous]
        public async Task<ActionResult<BookResponse>> GetBookById(int id)
        {
            var book = await _context.Books
                .Include(b => b.Publisher)
                .ThenInclude(p => p.User)
                .FirstOrDefaultAsync(b => b.BookId == id && b.Status == "Approved");

            if (book == null
                || !book.HasBorrowableRights
                || !await _storage.ExistsAsync(
                    book.BookId,
                    HttpContext.RequestAborted))
            {
                return NotFound("Book not found or not approved.");
            }

            var response = new BookResponse
            {
                BookId = book.BookId,
                Title = book.Title,
                Author = book.Author,
                Genre = book.Genre,
                Description = book.Description,
                ISBN = book.ISBN,
                PublishedAt = book.PublishedAt,
                CoverImageUrl = book.CoverImageUrl,
                RightsType = book.RightsType,
                LicenseName = book.LicenseName,
                RightsEvidenceUrl = book.RightsEvidenceUrl,
                Status = book.Status,
                PublisherName = book.Publisher.CompanyName ?? book.Publisher.User.Name
            };

            return Ok(response);
        }

        // List books that are approved
        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<IEnumerable<BookResponse>>> GetApprovedBooks()
        {
            var books = await _context.Books
                .Include(b => b.Publisher)
                .ThenInclude(p => p.User)
                .Where(b => b.Status == "Approved")
                .ToListAsync();

            var availableBooks = new List<Book>();

            foreach (var book in books)
            {
                if (book.HasBorrowableRights
                    && await _storage.ExistsAsync(
                        book.BookId,
                        HttpContext.RequestAborted))
                {
                    availableBooks.Add(book);
                }
            }

            books = availableBooks;

            var response = books.Select(book => new BookResponse
            {
                BookId = book.BookId,
                Title = book.Title,
                Author = book.Author,
                Genre = book.Genre,
                Description = book.Description,
                ISBN = book.ISBN,
                PublishedAt = book.PublishedAt,
                CoverImageUrl = book.CoverImageUrl,
                RightsType = book.RightsType,
                LicenseName = book.LicenseName,
                RightsEvidenceUrl = book.RightsEvidenceUrl,
                Status = book.Status,
                PublisherName = book.Publisher.CompanyName ?? book.Publisher.User.Name
            });

            return Ok(response);
        }
    }
}
