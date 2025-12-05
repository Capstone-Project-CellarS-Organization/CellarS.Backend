using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Models.DTO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
//using Microsoft.Build.Tasks;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class BooksController : ControllerBase
    {
        private readonly AppDbContext _context;

        public BooksController(AppDbContext context)
        {
            _context = context;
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
        [Authorize(Roles = "Publisher")]
        public async Task<ActionResult<BookResponse>> CreateBook([FromBody] CreateBookRequest request)
        {
            var userId = GetCurrentUserId();

            // Verify that the user is actually a publisher
            var publisher = await _context.Publishers
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.UserId == userId);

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
                Status = book.Status,
                PublisherName = publisher.CompanyName ?? publisher.User.Name
            };

            return CreatedAtAction(nameof(GetBookById), new { id = book.BookId }, response);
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
        [Authorize(Roles = "Publisher")]
        public async Task<ActionResult<IEnumerable<BookResponse>>> GetPublisherBooks()
        {
            var userId = GetCurrentUserId();

            var publisher = await _context.Publishers
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.UserId == userId);
            if (publisher == null)
            {
                return Forbid("You are not registered as a publisher.");
            }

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
                Status = book.Status,
                PublisherName = publisher.CompanyName ?? publisher.User.Name
            });

            return Ok(result);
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

            if (book == null)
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
                Status = book.Status,
                PublisherName = book.Publisher.CompanyName ?? book.Publisher.User.Name
            });

            return Ok(response);
        }
    }
}
