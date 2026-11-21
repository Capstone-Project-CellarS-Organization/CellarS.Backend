using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Azure.Storage.Blobs;

namespace CellarS.Backend.Controllers;

[ApiController]
[Route("api/classes")]
[Authorize]
public sealed class ClassesController(AppDbContext db, BlobServiceClient blobServiceClient) : ControllerBase
{
    private readonly BlobContainerClient _container = blobServiceClient.GetBlobContainerClient("book-content");

    [HttpGet("educator")]
    [Authorize(Roles = "Educator")]
    public async Task<IActionResult> GetEducatorClasses(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId) || !await db.Educators.AnyAsync(x => x.UserId == userId, cancellationToken))
            return Unauthorized();

        var classes = await db.Classes.Where(x => x.EducatorId == userId)
            .OrderBy(x => x.Title)
            .Select(x => new ClassSummary(x.ClassId, x.Title, x.ClassCode, x.Term,
                x.StudentClasses.Count,
                x.ClassBooks.Where(cb => cb.Book.Status == "Approved").Select(cb => new AssignedBook(
                    cb.Book.BookId, cb.Book.Title, cb.Book.Author, cb.Book.Genre, cb.Book.Description,
                    cb.Book.CoverImageUrl, cb.Book.ISBN, cb.Book.Status,
                    cb.Book.Publisher.CompanyName ?? cb.Book.Publisher.User.Name, cb.Book.PublishedAt,
                    cb.IsRequired)).ToList()))
            .ToListAsync(cancellationToken);
        return Ok(classes);
    }

    [HttpPost]
    [Authorize(Roles = "Educator")]
    public async Task<IActionResult> CreateClass([FromBody] CreateClassRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId) || !await db.Educators.AnyAsync(x => x.UserId == userId, cancellationToken))
            return Unauthorized();
        var title = request.Title?.Trim();
        if (string.IsNullOrWhiteSpace(title) || title.Length > 160)
            return BadRequest(new { error = "Enter a class name up to 160 characters." });

        string code;
        do { code = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)); }
        while (await db.Classes.AnyAsync(x => x.ClassCode == code, cancellationToken));
        var newClass = new Class { Title = title, Term = request.Term?.Trim(), ClassCode = code, EducatorId = userId };
        db.Classes.Add(newClass);
        await db.SaveChangesAsync(cancellationToken);
        return Created($"/api/classes/{newClass.ClassId}", new ClassCreated(newClass.ClassId, newClass.Title, code, newClass.Term));
    }

    [HttpGet("{classId:int}/students")]
    [Authorize(Roles = "Educator")]
    public async Task<IActionResult> GetClassStudents(
        int classId,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var educatorId))
            return Unauthorized();

        // Only the educator who owns this class can view its students.
        var classExists = await db.Classes.AnyAsync(
            x => x.ClassId == classId && x.EducatorId == educatorId,
            cancellationToken
        );

        if (!classExists)
            return NotFound(new { error = "Class not found." });

        // Retrieve enrolled students from the existing database.
        var students = await db.StudentClasses
            .Where(x => x.ClassId == classId)
            .OrderBy(x => x.Student.User.Name)
            .Select(x => new ClassStudentResponse(
                x.StudentId,
                x.Student.User.Name,
                x.Student.User.Email
            ))
            .ToListAsync(cancellationToken);

        return Ok(students);
    }

    [HttpPost("{classId:int}/students")]
    [Authorize(Roles = "Educator")]
    public async Task<IActionResult> AddStudent(int classId, [FromBody] AddStudentRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var educatorId)) return Unauthorized();
        var classEntity = await db.Classes.FirstOrDefaultAsync(x => x.ClassId == classId && x.EducatorId == educatorId, cancellationToken);
        if (classEntity is null) return NotFound(new { error = "Class not found." });
        if (string.IsNullOrWhiteSpace(request.Email)) return BadRequest(new { error = "Enter the student's email address." });
        var email = request.Email.Trim().ToLowerInvariant();
        var student = await db.Students.Include(x => x.User)
            .FirstOrDefaultAsync(x => x.User.Email.ToLower() == email && x.User.IsActive && x.User.EmailVerified, cancellationToken);
        if (student is null) return NotFound(new { error = "No active verified student account was found for that email." });
        if (await db.StudentClasses.AnyAsync(x => x.ClassId == classId && x.StudentId == student.UserId, cancellationToken))
            return Conflict(new { error = "That student is already in this class." });
        db.StudentClasses.Add(new StudentClass { ClassId = classId, StudentId = student.UserId, EnrolledAt = DateTime.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { message = "Student added to class." });
    }


    [HttpPost("{classId:int}/books/{bookId:int}")]
    [Authorize(Roles = "Educator")]
    public async Task<IActionResult> AssignBook(
        int classId,
        int bookId,
        [FromBody] AssignBookRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var educatorId))
            return Unauthorized();

        // Make sure the educator owns this class.
        var classExists = await db.Classes.AnyAsync(
            x => x.ClassId == classId &&
                 x.EducatorId == educatorId,
            cancellationToken);

        if (!classExists)
        {
            return NotFound(new
            {
                error = "Class not found."
            });
        }

        // Check book approval and documented sharing rights.
        var book = await db.Books.FirstOrDefaultAsync(
            x => x.BookId == bookId &&
                 x.Status == "Approved",
            cancellationToken);

        if (book is null || !book.HasBorrowableRights)
        {
            return BadRequest(new
            {
                error = "Only approved books with documented sharing rights can be assigned."
            });
        }

        // Check whether the PDF exists in Azure Blob Storage.
        var blob = _container.GetBlobClient($"{bookId}.pdf");

        var exists = await blob.ExistsAsync(cancellationToken);

        if (!exists.Value)
        {
            return BadRequest(new
            {
                error = "The PDF file is not available in Azure Blob Storage."
            });
        }

        // Create or update the class-book assignment.
        var assignment = await db.ClassBooks.FirstOrDefaultAsync(
            x => x.ClassId == classId &&
                 x.BookId == bookId,
            cancellationToken);

        if (assignment is null)
        {
            db.ClassBooks.Add(new ClassBook
            {
                ClassId = classId,
                BookId = bookId,
                AssignedById = educatorId,
                AssignedAt = DateTime.UtcNow,
                IsRequired = request.IsRequired
            });
        }
        else
        {
            assignment.IsRequired = request.IsRequired;
            assignment.AssignedById = educatorId;
            assignment.AssignedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);

        return Ok(new
        {
            message = "Book assigned successfully.",
            classId,
            bookId,
            isRequired = request.IsRequired
        });
    }


    [HttpGet("student")]
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> GetStudentClasses(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var studentId)) return Unauthorized();
        var classes = await db.StudentClasses.Where(x => x.StudentId == studentId)
            .OrderBy(x => x.Class.Title)
            .Select(x => new StudentClassSummary(x.Class.ClassId, x.Class.Title, x.Class.ClassCode,
                x.Class.Term, x.Class.Educator.User.Name,
                x.Class.ClassBooks.Where(cb => cb.Book.Status == "Approved").Select(cb => new AssignedBook(
                    cb.Book.BookId, cb.Book.Title, cb.Book.Author, cb.Book.Genre, cb.Book.Description,
                    cb.Book.CoverImageUrl, cb.Book.ISBN, cb.Book.Status,
                    cb.Book.Publisher.CompanyName ?? cb.Book.Publisher.User.Name, cb.Book.PublishedAt,
                    cb.IsRequired)).ToList()))
            .ToListAsync(cancellationToken);
        return Ok(classes);
    }

    [HttpPost("join")]
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> JoinClass([FromBody] JoinClassRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var studentId)) return Unauthorized();
        var code = request.ClassCode?.Trim().ToUpperInvariant();
        var classEntity = await db.Classes.FirstOrDefaultAsync(x => x.ClassCode == code, cancellationToken);
        if (classEntity is null) return NotFound(new { error = "That class code was not found." });
        if (!await db.Students.AnyAsync(x => x.UserId == studentId, cancellationToken)) return Forbid();
        if (await db.StudentClasses.AnyAsync(x => x.ClassId == classEntity.ClassId && x.StudentId == studentId, cancellationToken))
            return Conflict(new { error = "You have already joined this class." });
        db.StudentClasses.Add(new StudentClass { ClassId = classEntity.ClassId, StudentId = studentId, EnrolledAt = DateTime.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { message = "You joined the class." });
    }

    private bool TryGetUserId(out int id)
    {
        var value = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(value, out id);
    }

    public sealed record CreateClassRequest(string? Title, string? Term);
    public sealed record AddStudentRequest(string? Email);
    public sealed record AssignBookRequest(bool IsRequired = true);
    public sealed record JoinClassRequest(string? ClassCode);
    public sealed record ClassCreated(int ClassId, string Title, string ClassCode, string? Term);
    public sealed record ClassSummary(int ClassId, string Title, string ClassCode, string? Term, int StudentCount, List<AssignedBook> AssignedBooks);
    public sealed record StudentClassSummary(int ClassId, string Title, string ClassCode, string? Term, string EducatorName, List<AssignedBook> AssignedBooks);
    public sealed record AssignedBook(int BookId, string Title, string Author, string Genre, string? Description,
        string? CoverImageUrl, string? ISBN, string Status, string PublisherName, DateTime? PublishedAt, bool IsRequired);
    public sealed record ClassStudentResponse(
    int StudentId,
    string Name,
    string Email
);
}
