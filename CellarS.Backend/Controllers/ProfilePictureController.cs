using System.Security.Claims;
using Azure;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers;

[ApiController]
[Authorize]
[Route("api/me/profile-picture")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProfilePictureController(
    AppDbContext db, IProfilePictureStorage storage, ILogger<ProfilePictureController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var user = await CurrentUser(cancellationToken);
        if (user is null) return Unauthorized();
        if (!IsOwnedKey(user.ProfilePictureUrl, user.UserId)) return NotFound();
        try
        {
            var stream = await storage.OpenAsync(user.ProfilePictureUrl!, cancellationToken);
            return File(stream, "image/jpeg");
        }
        catch (RequestFailedException exception) when (exception.Status == 404) { return NotFound(); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception) { return StorageFailure(exception); }
    }

    [HttpPut]
    [RequestSizeLimit(ProfilePictureImage.MaximumBytes + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProfilePictureImage.MaximumBytes + 64 * 1024)]
    public async Task<IActionResult> Upload([FromForm] IFormFile file, CancellationToken cancellationToken)
    {
        var user = await CurrentUser(cancellationToken);
        if (user is null) return Unauthorized();
        if (file is null || file.Length is 0 or > ProfilePictureImage.MaximumBytes)
            return BadRequest(new { error = "Choose a JPEG or PNG image smaller than 5 MB." });

        byte[] image;
        await using (var buffer = new MemoryStream())
        {
            await file.CopyToAsync(buffer, cancellationToken);
            try { image = ProfilePictureImage.Normalize(buffer.ToArray()); }
            catch (ArgumentException exception) { return BadRequest(new { error = exception.Message }); }
        }

        var key = $"{user.UserId}/{Guid.NewGuid():N}.jpg";
        try
        {
            await using var content = new MemoryStream(image);
            await storage.UploadAsync(key, content, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await Cleanup(key, user.UserId);
            throw;
        }
        catch (Exception exception)
        {
            await Cleanup(key, user.UserId);
            return StorageFailure(exception);
        }

        // Only replace the version we read. Concurrent edits cannot delete a newer picture.
        int updated;
        try
        {
            updated = await db.Users.Where(item => item.UserId == user.UserId && item.IsActive
                && item.ProfilePictureUrl == user.ProfilePictureUrl)
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ProfilePictureUrl, key), cancellationToken);
        }
        catch
        {
            // A connection failure may occur after the DB committed. Do not delete the image
            // when the outcome is uncertain; an unreferenced blob is safer than a broken profile.
            logger.LogWarning("Could not confirm the profile-picture database update for user {UserId}.", user.UserId);
            throw;
        }
        if (updated == 0)
        {
            await Cleanup(key, user.UserId);
            return Conflict(new { error = "Your profile changed during this upload. Please try again." });
        }
        await Cleanup(user.ProfilePictureUrl, user.UserId);
        return Ok(new { profilePictureUrl = key });
    }

    [HttpDelete]
    public async Task<IActionResult> Delete(CancellationToken cancellationToken)
    {
        var user = await CurrentUser(cancellationToken);
        if (user is null) return Unauthorized();
        var updated = await db.Users.Where(item => item.UserId == user.UserId && item.IsActive
            && item.ProfilePictureUrl == user.ProfilePictureUrl)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ProfilePictureUrl, (string?)null), cancellationToken);
        if (updated == 0)
            return Conflict(new { error = "Your profile changed. Please refresh and try again." });
        await Cleanup(user.ProfilePictureUrl, user.UserId);
        return NoContent();
    }

    private async Task<User?> CurrentUser(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return null;
        return await db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.UserId == id && user.IsActive, cancellationToken);
    }

    private static bool IsOwnedKey(string? key, int userId)
    {
        var parts = key?.Split('/');
        return parts is { Length: 2 } && parts[0] == userId.ToString()
            && parts[1].EndsWith(".jpg", StringComparison.Ordinal)
            && Guid.TryParseExact(parts[1][..^4], "N", out _);
    }

    private async Task Cleanup(string? key, int userId)
    {
        if (!IsOwnedKey(key, userId)) return;
        try { await storage.DeleteAsync(key!, CancellationToken.None); }
        catch (Exception exception) { logger.LogWarning(exception, "Could not remove an unused profile picture for user {UserId}.", userId); }
    }

    private ObjectResult StorageFailure(Exception exception)
    {
        logger.LogError(exception, "Profile-picture storage is unavailable.");
        return StatusCode(503, new { error = "Profile pictures are temporarily unavailable. Please try again later." });
    }
}