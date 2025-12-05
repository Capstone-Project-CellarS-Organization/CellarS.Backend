/*using Amazon.S3;
using Amazon.S3.Transfer;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/files")]
public class FilesController : ControllerBase
{
    private readonly IAmazonS3 _s3;
    private readonly IConfiguration _config;

    public FilesController(IAmazonS3 s3, IConfiguration config)
    {
        _s3 = s3;
        _config = config;
    }

    [HttpPost("upload")]
    public async Task<IActionResult> Upload(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest("File is empty.");

        var bucket = _config["Aws:Bucket"];
        var key = $"books/{Guid.NewGuid()}-{file.FileName}";

        using var stream = file.OpenReadStream();
        var upload = new TransferUtility(_s3);
        await upload.UploadAsync(stream, bucket, key);

        return Ok(new
        {
            message = "Uploaded successfully",
            key = key
        });
    }
}*/

using CellarS.Backend.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;

namespace CellarS.Backend.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class FilesController : ControllerBase
    {
        private readonly IS3FileService _s3FileService;

        public FilesController(IS3FileService s3FileService)
        {
            _s3FileService = s3FileService;
        }

        [HttpPost("upload")]
        [DisableRequestSizeLimit]
        public async Task<IActionResult> Upload(IFormFile file, CancellationToken cancellationToken)
        {
            if (file == null || file.Length == 0)
                return BadRequest("File is required");

            var key = await _s3FileService.UploadAsync(file, cancellationToken);
            var url = $"https://{_s3FileService.BucketName}.s3.amazonaws.com/{key}";

            return Ok(new { key, url });
        }
    }
}
