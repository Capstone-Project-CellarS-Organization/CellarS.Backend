using System;

namespace CellarS.Backend.Models;

public class Educator
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public string? Department { get; set; }
    public string? OfficeHours { get; set; }
    public string? JobTitle { get; set; }

    public ICollection<Class> Classes { get; set; } = new List<Class>();
    public ICollection<ClassBook> AssignedClassBooks { get; set; } = new List<ClassBook>();
}
