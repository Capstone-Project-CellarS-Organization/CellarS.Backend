using System;

namespace CellarS.Backend.Models.DTO;

public class ApproveBookRequest
{
    public string? Note { get; set; }
    public bool RightsReviewed { get; set; }
}
