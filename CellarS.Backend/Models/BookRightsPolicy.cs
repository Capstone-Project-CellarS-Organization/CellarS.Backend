namespace CellarS.Backend.Models;

public static class BookRightsPolicy
{
    public const string PublicDomain = "PublicDomain";
    public const string OpenLicense = "OpenLicense";

    public static bool IsBorrowable(string? rightsType, string? licenseName, string? evidenceUrl)
    {
        if (string.IsNullOrWhiteSpace(rightsType) || rightsType.Length > 32
            || (licenseName?.Length ?? 0) > 128 || (evidenceUrl?.Length ?? 0) > 2048)
        {
            return false;
        }

        var hasEvidence = Uri.TryCreate(evidenceUrl, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && !string.IsNullOrWhiteSpace(uri.Host);

        if (!hasEvidence)
        {
            return false;
        }

        return string.Equals(rightsType, PublicDomain, StringComparison.OrdinalIgnoreCase)
            || (string.Equals(rightsType, OpenLicense, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(licenseName));
    }
}
