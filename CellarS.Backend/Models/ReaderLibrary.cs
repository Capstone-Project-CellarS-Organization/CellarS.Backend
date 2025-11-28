using System;

namespace CellarS.Backend.Models;

public class ReaderLibrary
{
    public int ReaderId { get; set; }
    public Reader Reader { get; set; } = null!;

    public int BookId { get; set; }
    public Book Book { get; set; } = null!;

    public DateTime AddedAt { get; set; }
    public string Source { get; set; } = "Manual"; // "Borrowed", "Recommended", "Manual"
}
