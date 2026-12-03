using System.Net.Http.Json;
using System.Text.Json.Serialization;
using LectureSearch.Application.Abstractions.AI;

namespace LectureSearch.Infrastructure.AI;

public sealed class OpenAiCompatibleEmbeddingService : IEmbeddingService
{
    private readonly HttpClient _http;
    private readonly string _model;
    private readonly int _dimensions;

    public OpenAiCompatibleEmbeddingService(HttpClient http, string endpoint, string model, int dimensions)
    {
        _http = http;
        _http.BaseAddress = new Uri(endpoint.TrimEnd('/') + "/");
        _model = model;
        _dimensions = dimensions;
    }

    public string ModelName => _model;
    public int Dimensions => _dimensions;

    public async Task<IReadOnlyList<float[]>> GenerateAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        var response = await _http.PostAsJsonAsync("embeddings", new EmbeddingRequest(_model, texts), ct);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Embedding provider returned an empty response");
        return payload.Data.OrderBy(x => x.Index).Select(x => x.Embedding).ToList();
    }

    public async Task<float[]> GenerateQueryAsync(string text, CancellationToken ct = default) =>
        (await GenerateAsync([text], ct))[0];

    private sealed record EmbeddingRequest([property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("input")] IReadOnlyList<string> Input);

    private sealed class EmbeddingResponse
    {
        [JsonPropertyName("data")]
        public List<EmbeddingData> Data { get; init; } = [];
    }

    private sealed class EmbeddingData
    {
        [JsonPropertyName("index")]
        public int Index { get; init; }
        [JsonPropertyName("embedding")]
        public float[] Embedding { get; init; } = [];
    }
}
