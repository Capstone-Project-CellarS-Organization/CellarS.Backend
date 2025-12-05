using Amazon.S3;
using Amazon.S3.Transfer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace CellarS.Backend.Services
{
    public class S3FileService : IS3FileService
    {
        private readonly IAmazonS3 _s3;
        public string BucketName { get; }

        public S3FileService(IAmazonS3 s3, IConfiguration configuration)
        {
            _s3 = s3;
            BucketName = configuration["S3:BucketName"] ?? "cellars-books-ayat";
        }

        public async Task<string> UploadAsync(IFormFile file, CancellationToken cancellationToken = default)
        {
            var key = $"uploads/{Guid.NewGuid()}_{file.FileName}";
            using var stream = file.OpenReadStream();
            var transfer = new TransferUtility(_s3);
            await transfer.UploadAsync(stream, BucketName, key, cancellationToken);
            return key;
        }
    }
}
