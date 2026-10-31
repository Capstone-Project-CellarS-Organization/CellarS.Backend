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
        public async Task<IActionResult> DeleteUser(
            int id,
            CancellationToken cancellationToken)
        {
            if (id == GetCurrentUserId())
            {
                return BadRequest(new
                {
                    error = "You cannot delete your own account."
                });
            }

            var user = await _context.Users
                .Include(u => u.ReaderProfile)
                .Include(u => u.PublisherProfile)
                .Include(u => u.EducatorProfile)
                .Include(u => u.StudentProfile)
                .Include(u => u.AdminProfile)
                .FirstOrDefaultAsync(
                    u => u.UserId == id,
                    cancellationToken);

            if (user is null)
            {
                return NotFound(new { error = "User not found." });
            }

            // Preserve records used by other people.
            var hasSharedRecords =
                await _context.Books.AnyAsync(
                    b => b.PublisherId == id || b.ApprovedById == id,
                    cancellationToken)
                || await _context.Classes.AnyAsync(
                    c => c.EducatorId == id,
                    cancellationToken)
                || await _context.ClassBooks.AnyAsync(
                    cb => cb.AssignedById == id,
                    cancellationToken)
                || await _context.BookApprovalHistories.AnyAsync(
                    h => h.AdminId == id,
                    cancellationToken);

            if (hasSharedRecords)
            {
                return Conflict(new
                {
                    error = "This account is linked to books, classes, or approval history. Deactivate it instead, or resolve those links before deleting it."
                });
            }

            // Remove only this user's personal records.
            _context.ReaderLibraries.RemoveRange(
                await _context.ReaderLibraries
                    .Where(x => x.ReaderId == id)
                    .ToListAsync(cancellationToken));

            _context.Loans.RemoveRange(
                await _context.Loans
                    .Where(x => x.ReaderId == id)
                    .ToListAsync(cancellationToken));

            _context.DownloadEvents.RemoveRange(
                await _context.DownloadEvents
                    .Where(x => x.ReaderId == id)
                    .ToListAsync(cancellationToken));

            _context.ReadingProgressEntries.RemoveRange(
                await _context.ReadingProgressEntries
                    .Where(x => x.UserId == id)
                    .ToListAsync(cancellationToken));

            _context.Recommendations.RemoveRange(
                await _context.Recommendations
                    .Where(x => x.UserId == id)
                    .ToListAsync(cancellationToken));

            _context.StudentClasses.RemoveRange(
                await _context.StudentClasses
                    .Where(x => x.StudentId == id)
                    .ToListAsync(cancellationToken));

            if (user.ReaderProfile is not null)
                _context.Readers.Remove(user.ReaderProfile);

            if (user.PublisherProfile is not null)
                _context.Publishers.Remove(user.PublisherProfile);

            if (user.EducatorProfile is not null)
                _context.Educators.Remove(user.EducatorProfile);

            if (user.StudentProfile is not null)
                _context.Students.Remove(user.StudentProfile);

            if (user.AdminProfile is not null)
                _context.Admins.Remove(user.AdminProfile);

            _context.Users.Remove(user);

            try
            {
                // One save keeps these database deletions together.
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception)
                when (exception.InnerException
                        is Microsoft.Data.SqlClient.SqlException sql
                    && sql.Number == 547)
            {
                return Conflict(new
                {
                    error = "Related records prevented deletion. Refresh the list and resolve those records, or deactivate the account."
                });
            }

            return Ok(new { message = "User deleted successfully." });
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
