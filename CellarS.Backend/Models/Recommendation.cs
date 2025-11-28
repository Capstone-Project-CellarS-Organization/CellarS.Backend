using System;

namespace CellarS.Backend.Models;

public class Recommendation
{
    public int RecommendationId { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int BookId { get; set; }
    public Book Book { get; set; } = null!;

    public DateTime RecommendedAt { get; set; }
    public string? Reason { get; set; }
    public bool IsSeen { get; set; }
    public bool IsDismissed { get; set; }
}
