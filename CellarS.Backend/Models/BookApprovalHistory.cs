using System;

namespace CellarS.Backend.Models;

public class BookApprovalHistory
{
    public int BookApprovalHistoryId { get; set; }

    public int BookId { get; set; }
    public Book Book { get; set; } = null!;

    public int AdminId { get; set; }
    public Admin Admin { get; set; } = null!;

    public string Action { get; set; } = null!; // "Approved", "Rejected", "Pending"
    public DateTime CreatedAt { get; set; }
    public string? Reason { get; set; } = null!;
}
