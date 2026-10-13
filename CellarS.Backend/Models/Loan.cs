using System;

namespace CellarS.Backend.Models;

public class Loan
{
    public int LoanId { get; set; }

    public int ReaderId { get; set; }
    public Reader Reader { get; set; } = null!;

    public int BookId { get; set; }
    public Book Book { get; set; } = null!;

    public DateTime BorrowedAt { get; set; }
    public DateTime DueAt { get; set; }
    public DateTime? ReturnedAt { get; set; }
    public string Status { get; set; } = "Active"; // "Active", "Returned", "Overdue", "Expired"
    public int RenewalCount { get; set; }
}
