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
                    Title = "The Hobbit",
                    Author = "J.R.R. Tolkien",
                    Genre = "Fantasy",
                    Description = "Bilbo Baggins leaves his comfortable home on an unexpected journey with a company of dwarves.",
                    CoverImageUrl = "TH",
                    PublisherId = publisherUser.UserId,
                    Status = "Approved",
                    ApprovedAt = DateTime.UtcNow
                },
                new Book
                {
                    Title = "The Fellowship of the Ring",
                    Author = "J.R.R. Tolkien",
                    Genre = "Fantasy",
                    Description = "Frodo Baggins begins a dangerous journey to destroy the One Ring.",
                    CoverImageUrl = "TFOTR",
                    PublisherId = publisherUser.UserId,
                    Status = "Approved",
                    ApprovedAt = DateTime.UtcNow
                },
                new Book
                {
                    Title = "The Two Towers",
                    Author = "J.R.R. Tolkien",
                    Genre = "Fantasy",
                    Description = "The companions continue their struggle against the growing power of Sauron.",
                    CoverImageUrl = "TTT",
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
}
