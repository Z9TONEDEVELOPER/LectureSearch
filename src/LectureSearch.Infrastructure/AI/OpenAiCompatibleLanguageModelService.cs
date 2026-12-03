using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace LectureSearch.Infrastructure.AI;

public sealed class OpenAiCompatibleLanguageModelService : LectureSearch.Application.Abstractions.AI.ILanguageModelService
{
    private readonly HttpClient _http;
    private readonly string _model;

    public OpenAiCompatibleLanguageModelService(HttpClient http, string endpoint, string model)
    {
        _http = http;
        _http.BaseAddress = new Uri(endpoint.TrimEnd('/') + "/");
        _model = model;
    }

    public async Task<string> GenerateAsync(string prompt, CancellationToken ct = default)
    {
        var response = await _http.PostAsJsonAsync("chat/completions", new ChatRequest(_model,
            [new ChatMessage("user", prompt)]), ct);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken: ct)
            ?? throw new InvalidOperationException("LLM returned an empty response");
        return payload.Choices.FirstOrDefault()?.Message?.Content?.Trim()
            ?? throw new InvalidOperationException("LLM returned no text");
    }

    private sealed record ChatRequest([property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<ChatMessage> Messages);
    private sealed record ChatMessage([property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string Content);
    private sealed class ChatResponse
    {
        [JsonPropertyName("choices")]
        public List<ChatChoice> Choices { get; init; } = [];
    }
    private sealed class ChatChoice
    {
        [JsonPropertyName("message")]
        public ChatMessage? Message { get; init; }
    }
}
