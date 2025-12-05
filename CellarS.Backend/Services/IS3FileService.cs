using Microsoft.AspNetCore.Http;

namespace CellarS.Backend.Services
{
    public interface IS3FileService
    {
        string BucketName { get; }
        Task<string> UploadAsync(IFormFile file, CancellationToken cancellationToken = default);
    }
}
