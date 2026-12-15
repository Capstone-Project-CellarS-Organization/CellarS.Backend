using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Route("api/publisher/me")]
[Authorize(Roles = "Reader,Publisher")]
public sealed class PublisherProfileController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var profile = await db.Publishers.AsNoTracking()
            .Where(item => item.UserId == userId)
            .Select(item => new PublisherProfileResponse(item.CompanyName, item.WebsiteUrl))
            .FirstOrDefaultAsync(cancellationToken);
        return Ok(new { isPublisher = profile != null, profile });
    }

    [HttpPut]
    public async Task<IActionResult> Save([FromBody] SavePublisherProfileRequest request, CancellationToken cancellationToken)
    {
        var companyName = request.CompanyName?.Trim();
        var websiteUrl = request.WebsiteUrl?.Trim();
        if (string.IsNullOrWhiteSpace(companyName) || companyName.Length > 120)
            return BadRequest(new { error = "Enter a publisher name between 1 and 120 characters." });
        if (!string.IsNullOrEmpty(websiteUrl)
            && (!Uri.TryCreate(websiteUrl, UriKind.Absolute, out var website)
                || website.Scheme != Uri.UriSchemeHttps
                || string.IsNullOrWhiteSpace(website.Host)))
            return BadRequest(new { error = "The website must be a valid HTTPS URL." });
        if (websiteUrl?.Length > 2048)
            return BadRequest(new { error = "The website URL is too long." });

        var userId = GetUserId();
        var user = await db.Users.Include(item => item.Role)
            .FirstOrDefaultAsync(item => item.UserId == userId && item.IsActive, cancellationToken);
        if (user == null) return Unauthorized(new { error = "User account is unavailable." });

        var profile = await db.Publishers.FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        if (profile == null)
        {
            profile = new Publisher { UserId = userId, User = user };
            db.Publishers.Add(profile);
        }
        profile.CompanyName = companyName;
        profile.WebsiteUrl = string.IsNullOrEmpty(websiteUrl) ? null : websiteUrl;
        await db.SaveChangesAsync(cancellationToken);

        return Ok(new { isPublisher = true, profile = new PublisherProfileResponse(profile.CompanyName, profile.WebsiteUrl) });
    }

    private int GetUserId()
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(subject, out var userId)) throw new InvalidOperationException("User ID not found in token.");
        return userId;
    }
}

public sealed record SavePublisherProfileRequest(string? CompanyName, string? WebsiteUrl);
public sealed record PublisherProfileResponse(string? CompanyName, string? WebsiteUrl);
