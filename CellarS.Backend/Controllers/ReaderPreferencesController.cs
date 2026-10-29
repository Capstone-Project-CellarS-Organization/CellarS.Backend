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
            reader.FontPreference);
    }

    [HttpPut]
    public async Task<ActionResult<ReaderPreferencesResponse>> Update(
        UpdateReaderPreferencesRequest request,
        CancellationToken cancellationToken)
    {
        var reader = await CurrentReader(cancellationToken);

        if (reader is null)
            return Unauthorized();

        reader.FontPreference = request.FontPreference
            ?? (request.UseDyslexicFont == true
                ? ReaderFonts.OpenDyslexic
                : ReaderFonts.System);

        reader.UseDyslexicFont =
            reader.FontPreference == ReaderFonts.OpenDyslexic;
                await context.SaveChangesAsync(cancellationToken);

        return new ReaderPreferencesResponse(
            reader.UseDyslexicFont,
            reader.FontPreference);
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

        return await context.Users.SingleOrDefaultAsync(
            u => u.UserId == userId
                && u.IsActive
                && u.Role.Name == "Reader",
            cancellationToken);
    }
}