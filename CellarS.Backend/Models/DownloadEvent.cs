using System;

namespace CellarS.Backend.Models;

public class DownloadEvent
{
    public int DownloadEventId { get; set; }

    public int ReaderId { get; set; }
    public Reader Reader { get; set; } = null!;

    public int BookId { get; set; }
    public Book Book { get; set; } = null!;

    public DateTime DownloadedAt { get; set; }
}
