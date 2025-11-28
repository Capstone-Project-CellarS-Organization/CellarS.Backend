using System;

namespace CellarS.Backend.Models;

public class Student
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public string? Program { get; set; }
    public string? StudentNumber { get; set; }
    public string? YearLevel { get; set; }
    public decimal? GPA { get; set; }

    public ICollection<StudentClass> StudentClasses { get; set; } = new List<StudentClass>();
}
