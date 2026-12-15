namespace CellarS.Backend.Models.DTO;

public sealed class UpdateBookRightsRequest
{
    public string? RightsType { get; set; }
    public string? LicenseName { get; set; }
    public string? RightsEvidenceUrl { get; set; }
    public bool RightsConfirmed { get; set; }
    public string? RightsHolderName { get; set; }
}
