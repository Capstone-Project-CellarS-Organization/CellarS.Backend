namespace CellarS.Backend.Models.DTO;

public class AuthResponse
{
    public string AccessToken { get; set; } = null!;
    public string TokenType { get; set; } = "Bearer";
    public DateTime ExpiresAt { get; set; }
    public AuthUserResponse User { get; set; } = null!;
}

public class AuthUserResponse
{
    public string Id { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string Role { get; set; } = null!;
    public bool UseDyslexicFont { get; set; }
    public string FontPreference { get; set; } = ReaderFonts.System;
    public string? ProfilePictureUrl { get; set; }
}
