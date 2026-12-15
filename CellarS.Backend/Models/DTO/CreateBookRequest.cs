using System;

namespace CellarS.Backend.Models.DTO;

public class CreateBookRequest
{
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
    public bool RightsConfirmed { get; set; }
    public string? RightsHolderName { get; set; }
}
