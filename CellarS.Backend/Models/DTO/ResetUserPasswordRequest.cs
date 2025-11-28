using System;

namespace CellarS.Backend.Models.DTO;

public class ResetUserPasswordRequest
{
    public string NewPassword { get; set; } = null!;
}
