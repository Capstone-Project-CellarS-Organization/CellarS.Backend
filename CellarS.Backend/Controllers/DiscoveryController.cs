using System.Security.Claims;
using Azure;
using CellarS.Backend.Data;
using CellarS.Backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Route("api/discovery")]
[Authorize(Roles = "Reader")]
public sealed class DiscoveryController(
    AppDbContext db,
    BookDiscoveryService discovery,
    ILogger<DiscoveryController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] string? query,
        [FromQuery] int? bookId,
        CancellationToken ct)
    {
        query = query?.Trim();

        if (bookId.HasValue
            ? bookId <= 0 || !string.IsNullOrEmpty(query)
            : string.IsNullOrEmpty(query) || query.Length > 500)
        {
            return BadRequest(new
            {
                message =
                    "Supply either a book ID or a search of 1–500 characters."
            });
        }

        var claim =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!int.TryParse(claim, out var id)
            || !await db.Readers.AnyAsync(
                r => r.UserId == id
                     && r.User.IsActive
                     && r.User.EmailVerified,
                ct))
        {
            return Unauthorized();
        }

        try
        {
            var result = await discovery.FindAsync(query, bookId, ct);

            return result == null
                ? NotFound(new
                {
                    message = "This book is no longer available."
                })
                : Ok(result);
        }
        catch (Exception ex) when (
            ex is EmbeddingUnavailableException or RequestFailedException)
        {
            logger.LogWarning(
                ex,
                "Book discovery is unavailable.");

            return StatusCode(503, new
            {
                message =
                    "Book discovery is unavailable. Please try again shortly."
            });
        }
    }
}