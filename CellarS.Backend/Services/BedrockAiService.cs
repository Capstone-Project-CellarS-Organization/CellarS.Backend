using Amazon.BedrockRuntime;
using Amazon.BedrockRuntime.Model;
using System.Text;
using System.Text.Json;

namespace CellarS.Backend.Services
{
    public class BedrockAiService
    {
        private readonly IAmazonBedrockRuntime _bedrockClient;
        private readonly ILogger<BedrockAiService> _logger;

        public BedrockAiService(
            IAmazonBedrockRuntime bedrockClient,
            ILogger<BedrockAiService> logger)
        {
            _bedrockClient = bedrockClient;
            _logger = logger;
        }

        public async Task<string> SimplifyTextAsync(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new ArgumentException("Text cannot be empty.");
            }

            var prompt =
                """
                You are an accessibility-focused reading assistant.

                Simplify the following text so it is easier to understand.

                Requirements:
                - Keep the original meaning.
                - Use simple vocabulary.
                - Use shorter sentences.
                - Do not add information that is not in the original text.
                - Return only the simplified text.

                Text:
                """ + text;

            var requestBody = new
            {
                anthropic_version = "bedrock-2023-05-31",
                max_tokens = 1000,
                temperature = 0.3,
                messages = new[]
                {
                    new
                    {
                        role = "user",
                        content = new[]
                        {
                            new
                            {
                                type = "text",
                                text = prompt
                            }
                        }
                    }
                }
            };

            var json = JsonSerializer.Serialize(requestBody);

            var request = new InvokeModelRequest
            {
                ModelId = "us.anthropic.claude-haiku-4-5-20251001-v1:0",
                ContentType = "application/json",
                Accept = "application/json",
                Body = new MemoryStream(Encoding.UTF8.GetBytes(json))
            };

            try
            {
                var response = await _bedrockClient.InvokeModelAsync(request);

                using var reader = new StreamReader(response.Body);
                var responseJson = await reader.ReadToEndAsync();

                using var document = JsonDocument.Parse(responseJson);

                var simplifiedText = document.RootElement
                    .GetProperty("content")[0]
                    .GetProperty("text")
                    .GetString();

                if (string.IsNullOrWhiteSpace(simplifiedText))
                {
                    throw new InvalidOperationException(
                        "Bedrock returned an empty response."
                    );
                }

                return simplifiedText.Trim();
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to simplify text using AWS Bedrock."
                );

                throw;
            }
        }
    }
}