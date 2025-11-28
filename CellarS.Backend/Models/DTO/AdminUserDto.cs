using System;

namespace CellarS.Backend.Models.DTO;

public class AdminUserDto
{
    public int UserId { get; set; }
    public string Email { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string Role { get; set; } = null!;
    public bool IsActive { get; set; }
}
