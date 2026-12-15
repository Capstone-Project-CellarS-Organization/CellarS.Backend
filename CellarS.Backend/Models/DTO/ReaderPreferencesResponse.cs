namespace CellarS.Backend.Models.DTO;

public record ReaderPreferencesResponse(
    bool UseDyslexicFont,
    string FontPreference,
    string PreferredGenres);
