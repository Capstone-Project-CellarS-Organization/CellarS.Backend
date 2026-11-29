using System.Security.Claims;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Models.DTO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Authorize(Roles = "Reader")]
[Route("api/readers/me/preferences")]
public class ReaderPreferencesController(AppDbContext context) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ReaderPreferencesResponse>> Get(
        CancellationToken cancellationToken)
    {
        var reader = await CurrentReader(cancellationToken);

        if (reader is null)
            return Unauthorized();

        return new ReaderPreferencesResponse(
            reader.UseDyslexicFont,
            reader.FontPreference,
            reader.ReaderProfile?.PreferredGenres ?? string.Empty);
    }

    [HttpPut]
    public async Task<ActionResult<ReaderPreferencesResponse>> Update(
        UpdateReaderPreferencesRequest request,
        CancellationToken cancellationToken)
    {
        var reader = await CurrentReader(cancellationToken);

        if (reader is null)
            return Unauthorized();

        if (request.FontPreference is not null || request.UseDyslexicFont.HasValue)
        {
            reader.FontPreference = request.FontPreference
                ?? (request.UseDyslexicFont == true
                    ? ReaderFonts.OpenDyslexic
                    : ReaderFonts.System);

            reader.UseDyslexicFont =
                reader.FontPreference == ReaderFonts.OpenDyslexic;
        }

        if (request.PreferredGenres is not null)
        {
            var genres = request.PreferredGenres
                .Split([',', ';', '|'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(genre => !string.IsNullOrWhiteSpace(genre))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var profile = await context.Readers.SingleOrDefaultAsync(
                item => item.UserId == reader.UserId,
                cancellationToken);
            if (profile is null) return BadRequest(new { error = "Reader profile not found." });
            profile.PreferredGenres = string.Join(",", genres);
        }

        await context.SaveChangesAsync(cancellationToken);

        return new ReaderPreferencesResponse(
            reader.UseDyslexicFont,
            reader.FontPreference,
            (await context.Readers.Where(item => item.UserId == reader.UserId)
                .Select(item => item.PreferredGenres).SingleOrDefaultAsync(cancellationToken)) ?? string.Empty);
    }

    private async Task<User?> CurrentReader(
        CancellationToken cancellationToken)
    {
        if (!int.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out var userId))
        {
            return null;
        }

        return await context.Users.Include(user => user.ReaderProfile).SingleOrDefaultAsync(
            u => u.UserId == userId
                && u.IsActive
                && u.Role.Name == "Reader",
            cancellationToken);
    }
}
