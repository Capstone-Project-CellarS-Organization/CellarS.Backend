using System.ComponentModel.DataAnnotations;

namespace CellarS.Backend.Models.DTO;

public class UpdateReaderPreferencesRequest : IValidatableObject
{
    // Retained for older app versions.
    public bool? UseDyslexicFont { get; set; }

    public string? FontPreference { get; set; }

    [MaxLength(500)]
    public string? PreferredGenres { get; set; }

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (FontPreference is null && UseDyslexicFont is null
            && PreferredGenres is null)
        {
            yield return new ValidationResult(
                "At least one preference must be provided.");
        }

        if (FontPreference is not null
            && !ReaderFonts.IsSupported(FontPreference))
        {
            yield return new ValidationResult(
                "Choose a supported font.",
                [nameof(FontPreference)]);
        }

        if (PreferredGenres is not null
            && PreferredGenres.Split([',', ';', '|'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Any(genre => genre.Length > 60))
        {
            yield return new ValidationResult(
                "Each preferred genre must be 60 characters or fewer.",
                [nameof(PreferredGenres)]);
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
