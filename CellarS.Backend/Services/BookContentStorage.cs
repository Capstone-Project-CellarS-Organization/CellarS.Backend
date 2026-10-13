namespace CellarS.Backend.Services;

public static class BookContentStorage
{
    public static string GetDirectory(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var configuredPath = configuration["BookContent:StoragePath"];
        var homeDirectory = Environment.GetEnvironmentVariable("HOME");
        var defaultPath = environment.IsDevelopment() || string.IsNullOrWhiteSpace(homeDirectory)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "book-content")
            : Path.Combine(homeDirectory, "data", "book-content");
        return Path.GetFullPath(configuredPath ?? defaultPath);
    }

    public static string GetBookPath(string contentDirectory, int bookId) =>
        Path.Combine(contentDirectory, $"{bookId}.pdf");
}
