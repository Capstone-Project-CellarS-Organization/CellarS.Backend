using System;

namespace CellarS.Backend.Models;

public class Publisher
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public string? CompanyName { get; set; }
    public string? WebsiteUrl { get; set; }
    
    public ICollection<Book> PublishedBooks { get; set; } = new List<Book>();
}
