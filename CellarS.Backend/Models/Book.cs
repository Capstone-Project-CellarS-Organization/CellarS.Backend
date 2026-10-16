using System;

namespace CellarS.Backend.Models;

public class Book
{
    public int BookId { get; set; }
    public string Title { get; set; } = null!;
    public string Author { get; set; } = null!;
    public string Genre { get; set; } = null!;
    public string? Description { get; set; }
    public string? ISBN { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string? CoverImageUrl { get; set; }
    public string? RightsType { get; set; }
    public string? LicenseName { get; set; }
    public string? RightsEvidenceUrl { get; set; }
    public string? RightsHolderName { get; set; }
    public DateTime? RightsConfirmedAt { get; set; }

    public bool HasBorrowableRights => BookRightsPolicy.IsBorrowable(RightsType, LicenseName, RightsEvidenceUrl);

    public int PublisherId { get; set; }
    public Publisher Publisher { get; set; } = null!;

    public string Status { get; set; } = "Pendiing"!; // "Pending", "Approved", "Rejected"
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedById { get; set; }
    public Admin? ApprovedBy { get; set; }
    public string? RejectedReason { get; set; }

    public ICollection<ClassBook> ClassBooks { get; set; } = new List<ClassBook>();
    public ICollection<Loan> Loans { get; set; } = new List<Loan>();
    public ICollection<ReaderLibrary> ReaderLibraryEntries { get; set; } = new List<ReaderLibrary>();
    public ICollection<DownloadEvent> DownloadEvents { get; set; } = new List<DownloadEvent>();
    public ICollection<ReadingProgress> ReadingProgressEntries { get; set; } = new List<ReadingProgress>();
    public ICollection<Recommendation> Recommendations { get; set; } = new List<Recommendation>();
    public ICollection<BookApprovalHistory> ApprovalHistory { get; set; } = new List<BookApprovalHistory>();
}
