using System;

namespace CellarS.Backend.Models;

public class User
{
    public int UserId { get; set; }
    public string Name { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public bool IsActive { get; set; } = true;
    public bool EmailVerified { get; set; } = true;
    public string? EmailVerificationTokenHash { get; set; }
    public DateTime? EmailVerificationExpiresAt { get; set; }
    public string? PasswordResetTokenHash { get; set; }
    public DateTime? PasswordResetExpiresAt { get; set; }
    public bool UseDyslexicFont { get; set; }
    public string FontPreference { get; set; } = ReaderFonts.System;
    public string? ProfilePictureUrl { get; set; }

    public int RoleId { get; set; }
    public Role Role { get; set; } = null!;

    public Reader? ReaderProfile { get; set; }
    public Admin? AdminProfile { get; set; }
    public Educator? EducatorProfile { get; set; }
    public Student? StudentProfile { get; set; }
    public Publisher? PublisherProfile { get; set; }

    public ICollection<ReadingProgress> ReadingProgressEntries { get; set; } = new List<ReadingProgress>();
    public ICollection<Recommendation> Recommendations { get; set; } = new List<Recommendation>();
}
