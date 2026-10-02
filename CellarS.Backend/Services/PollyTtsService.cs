using Amazon.Polly;
using Amazon.Polly.Model;

namespace CellarS.Backend.Services
{
    public class PollyTtsService
    {
        private readonly IAmazonPolly _pollyClient;

        public PollyTtsService(IAmazonPolly pollyClient)
        {
            _pollyClient = pollyClient;
        }

        public async Task<MemoryStream> SynthesizeSpeechAsync(
            string text,
            string voice = "Joanna",
            string language = "en-US")
        {
            var request = new SynthesizeSpeechRequest
            {
                Text = text,
                OutputFormat = OutputFormat.Mp3,
                VoiceId = voice,
                LanguageCode = language,
                Engine = Engine.Neural
            };

            var response = await _pollyClient.SynthesizeSpeechAsync(request);

            var audioStream = new MemoryStream();

            await response.AudioStream.CopyToAsync(audioStream);

            audioStream.Position = 0;

            return audioStream;
        }
    }
}