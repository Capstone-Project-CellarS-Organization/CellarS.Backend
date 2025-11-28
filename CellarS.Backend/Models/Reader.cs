using System;

namespace CellarS.Backend.Models;

public class Reader
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int MaxLoans { get; set; } = 5;
    public int DefaultLoanDays { get; set; } = 14;
    public string? PreferredGenres { get; set; }
    public decimal? FinesBalance { get; set; }
    
    public ICollection<Loan> Loans { get; set; } = new List<Loan>();
    public ICollection<ReaderLibrary> ReaderLibraryEntries { get; set; } = new List<ReaderLibrary>();
    public ICollection<DownloadEvent> DownloadEvents { get; set; } = new List<DownloadEvent>();
}
