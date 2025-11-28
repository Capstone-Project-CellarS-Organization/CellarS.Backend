using System;

namespace CellarS.Backend.Models;

public class Class
{
    public int ClassId { get; set; }

    public string ClassCode { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string? Term { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }

    public int EducatorId { get; set; }
    public Educator Educator { get; set; } = null!;

    public ICollection<StudentClass> StudentClasses { get; set; } = new List<StudentClass>();
    public ICollection<ClassBook> ClassBooks { get; set; } = new List<ClassBook>();
}
