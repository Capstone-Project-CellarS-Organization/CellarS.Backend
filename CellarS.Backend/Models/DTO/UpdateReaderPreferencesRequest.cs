using System.ComponentModel.DataAnnotations;

namespace CellarS.Backend.Models.DTO;

public class UpdateReaderPreferencesRequest : IValidatableObject
{
    // Retained for older app versions.
    public bool? UseDyslexicFont { get; set; }

    public string? FontPreference { get; set; }

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (FontPreference is null && UseDyslexicFont is null)
        {
            yield return new ValidationResult(
                "A font preference is required.");
        }

        if (FontPreference is not null
            && !ReaderFonts.IsSupported(FontPreference))
        {
            yield return new ValidationResult(
                "Choose a supported font.",
                [nameof(FontPreference)]);
        }

        if (FontPreference is not null
            && UseDyslexicFont.HasValue
            && UseDyslexicFont.Value
                != (FontPreference == ReaderFonts.OpenDyslexic))
        {
            yield return new ValidationResult(
                "Font preference fields disagree.");
        }
    }
}