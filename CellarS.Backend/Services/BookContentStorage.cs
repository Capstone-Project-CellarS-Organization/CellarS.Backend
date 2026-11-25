using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace CellarS.Backend.Services;

public sealed class BookContentStorage
{
    private readonly BlobContainerClient _container;

    public BookContentStorage(
        BlobServiceClient client,
        IConfiguration configuration)
    {
        var containerName =
            configuration["Storage:BooksContainer"] ?? "book-content";

        _container = client.GetBlobContainerClient(containerName);
    }

    private BlobClient Blob(int bookId) =>
        _container.GetBlobClient($"{bookId}.pdf");

    public async Task UploadAsync(
        int bookId,
        Stream pdf,
        CancellationToken cancellationToken)
    {
        await Blob(bookId).UploadAsync(
            pdf,
            new BlobUploadOptions
            {
                Conditions = new BlobRequestConditions
                {
                    IfNoneMatch = ETag.All
                },
                HttpHeaders = new BlobHttpHeaders
                {
                    ContentType = "application/pdf",
                    CacheControl = "private, no-store"
                }
            },
            cancellationToken);
    }

    public async Task<bool> ExistsAsync(
        int bookId,
        CancellationToken cancellationToken)
    {
        var response = await Blob(bookId)
            .ExistsAsync(cancellationToken);

        return response.Value;
    }

    public Task<Stream> OpenReadAsync(
        int bookId,
        CancellationToken cancellationToken) =>
        Blob(bookId).OpenReadAsync(
            new BlobOpenReadOptions(allowModifications: false),
            cancellationToken);
}