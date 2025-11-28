using System;

namespace CellarS.Backend.Models.DTO;

public class RegisterRequest
{
    public string Email { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string Password { get; set; } = null!;
    public string RoleName { get; set; } = "Reader";
    public string? ProfilePictureUrl { get; set; } = null;
    public string? PreferredGenres { get; set; } = null;
    public string? CompanyName { get; set; } = null;
    public string? WebsiteUrl { get; set; } = null;
    public string? Department { get; set; } = null;
    public string? OfficeHours { get; set; } = null;
    public string? JobTitle { get; set; } = null;
    public string? Program { get; set; } = null;
    public string? StudentNumber { get; set; } = null;
    public string? YearLevel { get; set; } = null;
    public decimal? GPA { get; set; } = null;
    public string? StaffTitle { get; set; } = null;
}
