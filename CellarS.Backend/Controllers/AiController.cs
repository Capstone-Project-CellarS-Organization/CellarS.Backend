using CellarS.Backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace CellarS.Backend.Controllers
{
    [ApiController]
    [Route("api/ai")]
    public class AiController : ControllerBase
    {
        private readonly BedrockAiService _aiService;
        private readonly ILogger<AiController> _logger;

        public AiController(
            BedrockAiService aiService,
            ILogger<AiController> logger)
        {
            _aiService = aiService;
            _logger = logger;
        }

        public class SimplifyRequest
        {
            public string Text { get; set; } = string.Empty;
        }

        [HttpPost("simplify")]
        public async Task<IActionResult> Simplify(
            [FromBody] SimplifyRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Text))
            {
                return BadRequest(new
                {
                    message = "Text cannot be empty."
                });
            }

            try
            {
                var simplifiedText =
                    await _aiService.SimplifyTextAsync(request.Text);

                return Ok(new
                {
                    simplifiedText
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "AI Simplify request failed."
                );

                return StatusCode(500, new
                {
                    message = "Failed to simplify text."
                });
            }
        }


        [HttpPost("explain")]
        public async Task<IActionResult> Explain(
            [FromBody] SimplifyRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Text))
            {
                return BadRequest(new
                {
                    message = "Text cannot be empty."
                });
            }

            try
            {
                var explanation =
                    await _aiService.ExplainTextAsync(request.Text);

                return Ok(new
                {
                    explanation
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "AI Explain request failed."
                );

                return StatusCode(500, new
                {
                    message = "Failed to explain text."
                });
            }
        }

    }
}