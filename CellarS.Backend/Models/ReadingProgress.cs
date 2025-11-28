using System;

namespace CellarS.Backend.Models;

public class ReadingProgress
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int BookId { get; set; }
    public Book Book { get; set; } = null!;

    public decimal ProgressPct { get; set; }
    public string? CurrentLocation { get; set; }
    public DateTime LastOpenedAt { get; set; }
}
