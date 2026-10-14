using System;

namespace CellarS.Backend.Models.DTO;

public class AdminBookDto
{
    public int BookId { get; set; }
    public string Title { get; set; } = null!;
    public string Author { get; set; } = null!;
    public string Status { get; set; } = null!;
    public string PublisherName { get; set; } = null!;
    public string? RightsType { get; set; }
    public string? LicenseName { get; set; }
    public string? RightsEvidenceUrl { get; set; }
    public string? RightsHolderName { get; set; }
    public DateTime? RightsConfirmedAt { get; set; }
}
