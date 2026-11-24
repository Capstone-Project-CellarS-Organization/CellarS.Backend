using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace CellarS.Backend.Services;

public sealed class EmbeddingUnavailableException(string message)
    : Exception(message);

public sealed class OpenAiBookEmbeddings(
    IHttpClientFactory clients,
    IConfiguration config,
    ILogger<OpenAiBookEmbeddings> logger) : IDisposable
{
    private readonly MemoryCache cache = new(
        new MemoryCacheOptions { SizeLimit = 2048 });

    private readonly SemaphoreSlim gate = new(1, 1);

    private readonly string model =
        config["OpenAI:EmbeddingModel"] ?? "text-embedding-3-small";

    private readonly string? apiKey = config["OpenAI:ApiKey"];

    public async Task<float[][]> GetAsync(
        string[] texts,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(model)
            || string.IsNullOrWhiteSpace(apiKey))
        {
            throw new EmbeddingUnavailableException(
                "OpenAI embeddings are not configured.");
        }

        await gate.WaitAsync(ct);

        try
        {
            var vectors = new Dictionary<string, float[]>();
            var missing = new List<string>();

            foreach (var text in texts.Distinct())
            {
                if (cache.TryGetValue(Key(text), out float[]? vector)
                    && vector != null)
                {
                    vectors[text] = vector;
                }
                else
                {
                    missing.Add(text);
                }
            }

            logger.LogInformation(
                "Embedding lookup: {CachedCount} cached texts, " +
                "{MissingCount} texts requiring OpenAI.",
                vectors.Count,
                missing.Count);

            foreach (var batch in missing.Chunk(16))
            {
                using var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    "https://api.openai.com/v1/embeddings");

                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", apiKey);

                request.Content = JsonContent.Create(new
                {
                    model = model,
                    input = batch,
                    encoding_format = "float"
                });

                using var client = clients.CreateClient("BookEmbeddings");
                using var response = await client.SendAsync(request, ct);

                if (!response.IsSuccessStatusCode)
                {
                    throw new EmbeddingUnavailableException(
                        $"OpenAI embeddings returned HTTP {(int)response.StatusCode}.");
                }

                using var document = JsonDocument.Parse(
                    await response.Content.ReadAsStringAsync(ct));

                    if (document.RootElement.TryGetProperty("usage", out var usage)
                        && usage.TryGetProperty("total_tokens", out var tokenValue)
                        && tokenValue.TryGetInt32(out var totalTokens))
                    {
                        logger.LogInformation(
                            "OpenAI embeddings succeeded. Model: {Model}; " +
                            "Inputs: {InputCount}; Tokens: {TokenCount}.",
                            model,
                            batch.Length,
                            totalTokens);
                    }

                var rows = document.RootElement
                    .GetProperty("data")
                    .EnumerateArray()
                    .ToArray();

                var indexes = new HashSet<int>();

                foreach (var row in rows)
                {
                    var index = row.GetProperty("index").GetInt32();

                    if (index < 0
                        || index >= batch.Length
                        || !indexes.Add(index))
                    {
                        throw new EmbeddingUnavailableException(
                            "Invalid embedding indexes.");
                    }

                    var vector = row.GetProperty("embedding")
                        .EnumerateArray()
                        .Select(v => v.GetSingle())
                        .ToArray();

                    var norm = Math.Sqrt(
                        vector.Sum(v => (double)v * v));

                    if (vector.Length == 0
                        || !double.IsFinite(norm)
                        || norm <= 0)
                    {
                        throw new EmbeddingUnavailableException(
                            "Invalid embedding vector.");
                    }

                    for (int i = 0; i < vector.Length; i++)
                    {
                        vector[i] = (float)(vector[i] / norm);
                    }

                    vectors[batch[index]] = vector;
                }

                if (indexes.Count != batch.Length)
                {
                    throw new EmbeddingUnavailableException(
                        "Incomplete embedding response.");
                }

                foreach (var text in batch)
                {
                    cache.Set(
                        Key(text),
                        vectors[text],
                        new MemoryCacheEntryOptions()
                            .SetSize(1)
                            .SetAbsoluteExpiration(TimeSpan.FromHours(24)));
                }
            }

            var result = texts.Select(t => vectors[t]).ToArray();

            if (result.Select(v => v.Length).Distinct().Count() > 1)
            {
                throw new EmbeddingUnavailableException(
                    "Embedding dimensions changed. Restart the backend.");
            }

            return result;
        }
        catch (OperationCanceledException)
            when (!ct.IsCancellationRequested)
        {
            throw new EmbeddingUnavailableException(
                "OpenAI embeddings timed out.");
        }
        catch (HttpRequestException)
        {
            throw new EmbeddingUnavailableException(
                "OpenAI embeddings could not be reached.");
        }
        catch (Exception ex) when (
            ex is JsonException
                or KeyNotFoundException
                or InvalidOperationException
                or FormatException)
        {
            throw new EmbeddingUnavailableException(
                "OpenAI returned an invalid embedding response.");
        }
        finally
        {
            gate.Release();
        }
    }

    private static string Key(string text) =>
        Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public void Dispose()
    {
        cache.Dispose();
        gate.Dispose();
    }
}