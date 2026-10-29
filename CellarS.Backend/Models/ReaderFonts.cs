namespace CellarS.Backend.Models;

public static class ReaderFonts
{
    public const string System = "system";
    public const string OpenDyslexic = "openDyslexic";

    public static bool IsSupported(string value) => value is
        System or OpenDyslexic or "serif" or "rounded" or "monospaced";
}