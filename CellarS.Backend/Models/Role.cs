using System;

namespace CellarS.Backend.Models;

public class Role
{
    public int RoleId { get; set; }
    public string Name { get; set; } = null!;
    public string? Description { get; set; }

    public ICollection<User> Users { get; set; } = new List<User>();
}
