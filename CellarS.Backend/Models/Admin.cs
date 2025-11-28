using System;

namespace CellarS.Backend.Models;

public class Admin
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public string StaffTitle { get; set; } = null!;

    public ICollection<BookApprovalHistory> BookApprovalActions { get; set; } = new List<BookApprovalHistory>();
}
