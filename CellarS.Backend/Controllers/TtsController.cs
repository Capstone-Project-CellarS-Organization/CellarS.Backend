using CellarS.Backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace CellarS.Backend.Controllers
{
    [ApiController]
    [Route("api/tts")]
    public class TtsController : ControllerBase
    {
        private readonly PollyTtsService _ttsService;

        public TtsController(PollyTtsService ttsService)
        {
            _ttsService = ttsService;
        }

        public class SynthesizeRequest
        {
            public string Text { get; set; } = string.Empty;

            public string Voice { get; set; } = "Joanna";

            public string Language { get; set; } = "en-US";
        }

        [HttpPost("synthesize")]
        public async Task<IActionResult> Synthesize(
            [FromBody] SynthesizeRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Text))
            {
                return BadRequest("Text is required.");
            }

            try
            {
                var audioStream =
                    await _ttsService.SynthesizeSpeechAsync(
                        request.Text,
                        request.Voice,
                        request.Language
                    );

                return File(
                    audioStream,
                    "audio/mpeg",
                    "speech.mp3"
                );
            }
            catch (Exception ex)
            {
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        message = "Failed to synthesize speech.",
                        error = ex.Message
                    }
                );
            }
        }
    }
}