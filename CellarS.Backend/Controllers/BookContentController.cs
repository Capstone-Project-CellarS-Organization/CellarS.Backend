using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CellarS.Backend.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Route("api/books/{bookId:int}/content")]
public sealed class BookContentController : ControllerBase
{
    private const long MaximumPdfSize = 50 * 1024 * 1024;
    private readonly AppDbContext _db;
    private readonly string _contentDirectory;

    public BookContentController(AppDbContext db, IConfiguration configuration, IWebHostEnvironment environment)
    {
        _db = db;
        var configuredPath = configuration["BookContent:StoragePath"];
        var homeDirectory = Environment.GetEnvironmentVariable("HOME");
        var defaultPath = environment.IsDevelopment() || string.IsNullOrWhiteSpace(homeDirectory)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "book-content")
            : Path.Combine(homeDirectory, "data", "book-content");
        _contentDirectory = Path.GetFullPath(configuredPath ?? defaultPath);
    }

    [HttpPost]
    [Authorize(Roles = "Publisher")]
    [RequestSizeLimit(MaximumPdfSize + 64 * 1024)]
    public async Task<IActionResult> Upload(int bookId, IFormFile file, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized(new { error = "Invalid user token." });
        if (file is null || file.Length is 0 or > MaximumPdfSize)
            return BadRequest(new { error = "Choose a PDF file smaller than 50 MB." });
        if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Only PDF books are supported." });

        var isOwner = await _db.Books.AnyAsync(book => book.BookId == bookId && book.PublisherId == userId, cancellationToken);
        if (!isOwner)
            return NotFound(new { error = "Book not found for this publisher." });

        await using var input = file.OpenReadStream();
        var signature = new byte[5];
        var signatureLength = await input.ReadAsync(signature, cancellationToken);
        if (signatureLength != signature.Length || !signature.AsSpan().SequenceEqual("%PDF-"u8))
            return BadRequest(new { error = "The selected file is not a valid PDF." });
        input.Position = 0;

        Directory.CreateDirectory(_contentDirectory);
        var destination = GetBookPath(bookId);
        await using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await input.CopyToAsync(output, cancellationToken);
        return NoContent();
    }

    [HttpGet]
    [Authorize(Roles = "Reader")]
    public async Task<IActionResult> Read(int bookId, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized(new { error = "Invalid user token." });

        var canRead = await _db.ReaderLibraries.AnyAsync(entry => entry.ReaderId == userId
            && entry.BookId == bookId && entry.Book.Status == "Approved", cancellationToken);
        if (!canRead)
            return NotFound(new { error = "This approved book is not in your library." });

        var path = GetBookPath(bookId);
        if (!System.IO.File.Exists(path))
            return NotFound(new { error = "The publisher has not uploaded this book yet." });

        return PhysicalFile(path, "application/pdf", enableRangeProcessing: true);
    }

    private string GetBookPath(int bookId) => Path.Combine(_contentDirectory, $"{bookId}.pdf");

    private bool TryGetUserId(out int userId)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(subject, out userId);
    }
}
