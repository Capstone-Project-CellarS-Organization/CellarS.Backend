using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace CellarS.Backend.Services;

public interface IProfilePictureStorage
{
    Task UploadAsync(string key, Stream image, CancellationToken cancellationToken);
    Task<Stream> OpenAsync(string key, CancellationToken cancellationToken);
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}

public sealed class ProfilePictureStorage(BlobServiceClient client, IConfiguration configuration) : IProfilePictureStorage
{
    private BlobContainerClient Container() => client.GetBlobContainerClient(
        configuration["Storage:ProfilePicturesContainer"] ?? "profile-pictures");

    public async Task UploadAsync(string key, Stream image, CancellationToken cancellationToken)
    {
        await Container().GetBlobClient(key).UploadAsync(image, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "image/jpeg", CacheControl = "private, no-store" }
        }, cancellationToken);
    }

    public async Task<Stream> OpenAsync(string key, CancellationToken cancellationToken)
    {
        var response = await Container().GetBlobClient(key).DownloadStreamingAsync(cancellationToken: cancellationToken);
        return response.Value.Content;
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken) =>
        await Container().GetBlobClient(key).DeleteIfExistsAsync(cancellationToken: cancellationToken);
}