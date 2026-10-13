using System.Security.Cryptography;
using CellarS.Backend.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Data;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var environment = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
        if (string.Equals(configuration["Database:Provider"], "SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            await db.Database.MigrateAsync();
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
            await EnsureSqliteBookRightsColumnsAsync(db);
        }

        if (!await db.Books.AnyAsync())
        {
            var publisherRole = await db.Roles.FirstOrDefaultAsync(role => role.Name == "Publisher");
            if (publisherRole == null)
            {
                throw new InvalidOperationException("The Publisher role is missing from the database.");
            }

            var publisherUser = new User
            {
                Name = "CellarS Sample Catalog",
                Email = "sample-catalog@cellars.local",
                RoleId = publisherRole.RoleId,
                CreatedAt = DateTime.UtcNow,
                IsActive = true
            };
            var temporaryPassword = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            publisherUser.PasswordHash = new PasswordHasher<User>()
                .HashPassword(publisherUser, temporaryPassword);

            db.Users.Add(publisherUser);
            await db.SaveChangesAsync();

            db.Publishers.Add(new Publisher
            {
                UserId = publisherUser.UserId,
                CompanyName = "CellarS Sample Catalog"
            });

            db.Books.AddRange(
                new Book
                {
                    Title = "Pride and Prejudice",
                    Author = "Jane Austen",
                    Genre = "Romance",
                    Description = "A public-domain novel. Add a reader-ready edition from the linked source before borrowing.",
                    CoverImageUrl = "PrideAndPrejudice",
                    RightsType = BookRightsPolicy.PublicDomain,
                    RightsEvidenceUrl = "https://www.gutenberg.org/ebooks/1342",
                    PublisherId = publisherUser.UserId,
                    Status = "Approved",
                    ApprovedAt = DateTime.UtcNow
                },
                new Book
                {
                    Title = "Frankenstein; or, The Modern Prometheus",
                    Author = "Mary Shelley",
                    Genre = "Gothic Fiction",
                    Description = "A public-domain novel. Add a reader-ready edition from the linked source before borrowing.",
                    CoverImageUrl = "Frankenstein",
                    RightsType = BookRightsPolicy.PublicDomain,
                    RightsEvidenceUrl = "https://www.gutenberg.org/ebooks/84",
                    PublisherId = publisherUser.UserId,
                    Status = "Approved",
                    ApprovedAt = DateTime.UtcNow
                },
                new Book
                {
                    Title = "Alice's Adventures in Wonderland",
                    Author = "Lewis Carroll",
                    Genre = "Fantasy",
                    Description = "A public-domain novel. Add a reader-ready edition from the linked source before borrowing.",
                    CoverImageUrl = "AliceInWonderland",
                    RightsType = BookRightsPolicy.PublicDomain,
                    RightsEvidenceUrl = "https://www.gutenberg.org/ebooks/11",
                    PublisherId = publisherUser.UserId,
                    Status = "Approved",
                    ApprovedAt = DateTime.UtcNow
                }
            );

            await db.SaveChangesAsync();
        }

        if (!configuration.GetValue<bool>("ReaderDemo:SeedPreview"))
        {
            return;
        }

        var samplePublisher = await db.Publishers
            .Include(publisher => publisher.User)
            .FirstOrDefaultAsync(publisher => publisher.User.Email == "sample-catalog@cellars.local");
        if (samplePublisher == null)
        {
            throw new InvalidOperationException("The sample catalog publisher is missing.");
        }

        var previewBook = await db.Books.FirstOrDefaultAsync(book => book.Title == "CellarS Reader Preview");
        if (previewBook == null)
        {
            previewBook = new Book
            {
                Title = "CellarS Reader Preview",
                Author = "CellarS Demo",
                Genre = "Demo",
                Description = "A short original sample for trying the CellarS PDF reader.",
                PublisherId = samplePublisher.UserId,
                Status = "Approved",
                ApprovedAt = DateTime.UtcNow
            };
            db.Books.Add(previewBook);
            await db.SaveChangesAsync();
        }

        var sourceFile = Path.Combine(environment.ContentRootPath, "App_Data", "reader-preview.pdf");
        if (!File.Exists(sourceFile))
        {
            throw new FileNotFoundException("The configured reader preview PDF is missing.", sourceFile);
        }

        var contentDirectory = Path.GetFullPath(configuration["BookContent:StoragePath"]
            ?? Path.Combine(environment.ContentRootPath, "App_Data", "book-content"));
        Directory.CreateDirectory(contentDirectory);
        var destination = Path.Combine(contentDirectory, $"{previewBook.BookId}.pdf");
        if (!File.Exists(destination))
        {
            File.Copy(sourceFile, destination);
        }
    }

    private static async Task EnsureSqliteBookRightsColumnsAsync(AppDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync();
        }

        try
        {
            await using var inspect = connection.CreateCommand();
            inspect.CommandText = "PRAGMA table_info('Books');";
            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var reader = await inspect.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    columns.Add(reader.GetString(1));
                }
            }

            foreach (var (name, sqlType) in new[]
            {
                ("RightsType", "TEXT NULL"),
                ("LicenseName", "TEXT NULL"),
                ("RightsEvidenceUrl", "TEXT NULL")
            })
            {
                if (columns.Contains(name))
                {
                    continue;
                }

                await using var alter = connection.CreateCommand();
                alter.CommandText = $"ALTER TABLE \"Books\" ADD COLUMN \"{name}\" {sqlType};";
                await alter.ExecuteNonQueryAsync();
            }
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }
    }
}
