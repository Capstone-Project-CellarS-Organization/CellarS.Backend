using System;

namespace CellarS.Backend.Models.DTO;

public class AuthResponse
{
    public string Token { get; set; } = null!;
    public DateTime ExpiresAt { get; set; }
    public string Email { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string Role { get; set; } = null!;
    public bool UseDyslexicFont { get; set; }
}
