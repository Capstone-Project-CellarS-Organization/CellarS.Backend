using System;

namespace CellarS.Backend.Models;

public class ClassBook
{
    public int ClassId { get; set; }
    public Class Class { get; set; } = null!;

    public int BookId { get; set; }
    public Book Book { get; set; } = null!;

    public int AssignedById { get; set; }
    public Educator AssignedBy { get; set; } = null!;

    public DateTime AssignedAt { get; set; }
    public bool IsRequired { get; set; }
}
