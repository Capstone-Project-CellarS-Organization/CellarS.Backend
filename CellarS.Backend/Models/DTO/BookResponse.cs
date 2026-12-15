using System;

namespace CellarS.Backend.Models.DTO;

public class BookResponse
{
    public int BookId { get; set; }
    public string Title { get; set; } = null!;
    public string Author { get; set; } = null!;
    public string Genre { get; set; } = null!;
    public string? Description { get; set; }
    public string? ISBN { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string? CoverImageUrl { get; set; }

    public string Status { get; set; } = null!;
    public string PublisherName { get; set; } = null!;
    public string? RightsType { get; set; }
    public string? LicenseName { get; set; }
    public string? RightsEvidenceUrl { get; set; }
    public string? RightsHolderName { get; set; }
    public DateTime? LoanBorrowedAt { get; set; }
    public DateTime? LoanDueAt { get; set; }
    public string? LoanStatus { get; set; }
    public int? LoanRenewalCount { get; set; }
}
