using System.Security.Claims;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Models.DTO;
using CellarS.Backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;

namespace CellarS.Backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IPasswordHasher<User> _passwordHasher;
        private readonly BookContentStorage _storage;

        public AdminController(
            AppDbContext context,
            IPasswordHasher<User> passwordHasher,
            BookContentStorage storage)
        {
            _context = context;
            _passwordHasher = passwordHasher;
            _storage = storage;
        }

        private int GetCurrentUserId()
        {
            var sub = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (sub == null)
            {
                throw new InvalidOperationException("User ID not found in token.");
            }

            return int.Parse(sub);
        }

        // User Management
        // GET: api/admin/users
        [HttpGet("users")]
        public async Task<ActionResult<IEnumerable<AdminUserDto>>> GetAllUsers()
        {
            var users = await _context.Users
                .Include(u => u.Role)
                .ToListAsync();

            var result = users.Select(u => new AdminUserDto
            {
                UserId = u.UserId,
                Email = u.Email,
                Name = u.Name,
                Role = u.Role.Name,
                IsActive = u.IsActive
            });

            return Ok(result);
        }

        // PATCH: api/admin/users/{id}/status
        [HttpPatch("users/{id:int}/status")]
        public async Task<IActionResult> UpdateUserStatus(int id, [FromBody] UpdateUserStatusRequest request)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null)
            {
                return NotFound("User not found.");
            }

            var currentUserId = GetCurrentUserId();
            if (user.UserId == currentUserId)
            {
                return BadRequest("You cannot change your own account status.");
            }

            user.IsActive = request.IsActive;
            await _context.SaveChangesAsync();

            return Ok(new { Message = "User status updated successfully." });
        }

        // DELETE: api/admin/users/{id}/
        [HttpDelete("users/{id:int}")]
        public async Task<IActionResult> DeleteUser(int id)
        {
            var user = await _context.Users
                .Include(u => u.ReaderProfile)
                .Include(u => u.PublisherProfile)
                .Include(u => u.EducatorProfile)
                .Include(u => u.StudentProfile)
                .Include(u => u.AdminProfile)
                .FirstOrDefaultAsync(u => u.UserId == id);
            
            if (user == null)
            {
                return NotFound("User not found.");
            }

            var currentUserId = GetCurrentUserId();
            if (user.UserId == currentUserId)
            {
                return BadRequest("You cannot delete your own account.");
            }

            if (user.ReaderProfile != null) _context.Readers.Remove(user.ReaderProfile);
            if (user.PublisherProfile != null) _context.Publishers.Remove(user.PublisherProfile);
            if (user.EducatorProfile != null) _context.Educators.Remove(user.EducatorProfile);
            if (user.StudentProfile != null) _context.Students.Remove(user.StudentProfile);
            if (user.AdminProfile != null) _context.Admins.Remove(user.AdminProfile);

            _context.Recommendations.RemoveRange(
            await _context.Recommendations
                .Where(r => r.UserId == id)
                .ToListAsync());

            _context.Users.Remove(user);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "User deleted successfully." });
        }

        // Book Management
        // GET: api/admin/books/approved
        [HttpGet("books/approved")]
        public async Task<ActionResult<IEnumerable<AdminBookDto>>> GetApprovedBooks()
        {
            var books = await _context.Books
                .Include(b => b.Publisher)
                .ThenInclude(p => p.User)
                .Where(b => b.Status == "Approved")
                .ToListAsync();

            var result = books.Select(b => new AdminBookDto
            {
                BookId = b.BookId,
                Title = b.Title,
                Author = b.Author,
                Status = b.Status,
                PublisherName = b.Publisher.CompanyName ?? b.Publisher.User.Name,
                RightsType = b.RightsType,
                LicenseName = b.LicenseName,
                RightsEvidenceUrl = b.RightsEvidenceUrl,
                RightsHolderName = b.RightsHolderName,
                RightsConfirmedAt = b.RightsConfirmedAt
            });

            return Ok(result);
        }

        // DELETE: api/admin/books/{id}
        [HttpDelete("books/{id:int}")]
        public async Task<IActionResult> DeleteBook(int id)
        {
            var book = await _context.Books.FindAsync(id);
            if (book == null)
            {
                return NotFound("Book not found.");
            }

            _context.Recommendations.RemoveRange(
            await _context.Recommendations
                .Where(r => r.BookId == id)
                .ToListAsync());

            _context.Books.Remove(book);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Book deleted successfully." });
        }

        // Pending Book Approvals
        // GET: api/admin/books/pending
        [HttpGet("books/pending")]
        public async Task<ActionResult<IEnumerable<AdminBookDto>>> GetPendingBooks()
        {
            var books = await _context.Books
                .Include(b => b.Publisher)
                .ThenInclude(p => p.User)
                .Where(b => b.Status == "Pending")
                .ToListAsync();

            var result = books.Select(b => new AdminBookDto
            {
                BookId = b.BookId,
                Title = b.Title,
                Author = b.Author,
                Status = b.Status,
                PublisherName = b.Publisher.CompanyName ?? b.Publisher.User.Name,
                RightsType = b.RightsType,
                LicenseName = b.LicenseName,
                RightsEvidenceUrl = b.RightsEvidenceUrl,
                RightsHolderName = b.RightsHolderName,
                RightsConfirmedAt = b.RightsConfirmedAt
            });

            return Ok(result);
        }

        // POST: api/admin/books/{id}/approve
        [HttpPost("books/{id:int}/approve")]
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

            if (!BookRightsPolicy.IsBorrowable(
                    book.RightsType,
                    book.LicenseName,
                    book.RightsEvidenceUrl)
                || !await _storage.ExistsAsync(
                    book.BookId,
                    HttpContext.RequestAborted))
            {
                return BadRequest(new
                {
                    error = "The book needs valid rights evidence and an uploaded reader-ready PDF before approval."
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
                CreatedAt = DateTime.UtcNow,
                Reason = request.Note
            });

            await _context.SaveChangesAsync();

            return Ok(new { Message = "Book approved." });
        }

        // POST: api/admin/books/{id}/reject
        [HttpPost("books/{id:int}/reject")]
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
                CreatedAt = DateTime.UtcNow,
                Reason = request.Reason
            });

            await _context.SaveChangesAsync();

            return Ok(new { Message = "Book rejected." });
        }
    }
}
