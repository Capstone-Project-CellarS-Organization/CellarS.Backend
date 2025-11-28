using System;

namespace CellarS.Backend.Models;

public class RevokedToken
{
    public int Id { get; set; }
    public string Token { get; set; } = null!;
    public DateTime ExpiresAt { get; set; }
}
