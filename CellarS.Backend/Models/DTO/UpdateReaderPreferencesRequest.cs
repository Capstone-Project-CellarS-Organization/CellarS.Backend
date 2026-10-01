using System.ComponentModel.DataAnnotations;

namespace CellarS.Backend.Models.DTO;

public class UpdateReaderPreferencesRequest
{
    [Required]
    public bool? UseDyslexicFont { get; set; }
}