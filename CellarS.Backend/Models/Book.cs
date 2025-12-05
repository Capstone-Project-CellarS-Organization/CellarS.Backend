using System;
using System.Collections.Generic;

namespace CellarS.Backend.Models
{
    public class Book
    {
        public int BookId { get; set; }

        // Basic book info
        public string Title { get; set; } = null!;
        public string Author { get; set; } = null!;
        public string Genre { get; set; } = null!;
        public string? Description { get; set; }
        public string? ISBN { get; set; }
        public DateTime? PublishedAt { get; set; }
        public string? CoverImageUrl { get; set; }

        // Who published the book (Publisher is a profile of User)
        public int PublisherId { get; set; }
        public Publisher Publisher { get; set; } = null!;

        // S3 placeholder – JUST a string for now
        public string? S3Key { get; set; }

        // Approval workflow
        public string Status { get; set; } = "Pending";  // "Pending", "Approved", "Rejected"
        public DateTime? ApprovedAt { get; set; }
        public int? ApprovedById { get; set; }
        public Admin? ApprovedBy { get; set; }
        public string? RejectedReason { get; set; }

        // Relationships (you already had these)
        public ICollection<ClassBook> ClassBooks { get; set; } = new List<ClassBook>();
        public ICollection<Loan> Loans { get; set; } = new List<Loan>();
        public ICollection<ReaderLibrary> ReaderLibraryEntries { get; set; } = new List<ReaderLibrary>();
        public ICollection<DownloadEvent> DownloadEvents { get; set; } = new List<DownloadEvent>();
        public ICollection<ReadingProgress> ReadingProgressEntries { get; set; } = new List<ReadingProgress>();
        public ICollection<Recommendation> Recommendations { get; set; } = new List<Recommendation>();
        public ICollection<BookApprovalHistory> ApprovalHistory { get; set; } = new List<BookApprovalHistory>();
    }
}
