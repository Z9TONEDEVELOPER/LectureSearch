using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace LectureSearch.Infrastructure.AI;

public sealed class OpenAiCompatibleLanguageModelService : LectureSearch.Application.Abstractions.AI.ILanguageModelService
{
    private readonly HttpClient _http;
    private readonly string _model;
    private readonly string? _apiKey;
    private readonly Func<CancellationToken, Task<string>>? _accessTokenProvider;

    public OpenAiCompatibleLanguageModelService(HttpClient http, string endpoint, string model, string? apiKey = null,
        Func<CancellationToken, Task<string>>? accessTokenProvider = null)
    {
        _http = http;
        _http.BaseAddress = new Uri(endpoint.TrimEnd('/') + "/");
        _model = model;
        _apiKey = apiKey;
        _accessTokenProvider = accessTokenProvider;
    }

    public async Task<string> GenerateAsync(string prompt, CancellationToken ct = default)
    {
        var token = _accessTokenProvider is null ? _apiKey : await _accessTokenProvider(ct);
        HttpResponseMessage response;
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions")
            {
                Content = JsonContent.Create(new ChatRequest(_model, [new ChatMessage("user", prompt)]))
            };
            if (!string.IsNullOrWhiteSpace(token))
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            response = await _http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode || !IsTransient(response.StatusCode) || attempt >= 2)
                break;

            var retryAfter = response.Headers.RetryAfter?.Delta;
            response.Dispose();
            var delay = retryAfter is { } requestedDelay
                ? TimeSpan.FromSeconds(Math.Clamp(requestedDelay.TotalSeconds, 1, 30))
                : TimeSpan.FromSeconds(Math.Pow(2, attempt));
            await Task.Delay(delay, ct);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"LLM provider returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).",
                    null, response.StatusCode);

            var payload = await response.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken: ct)
                ?? throw new InvalidOperationException("LLM returned an empty response");
            return payload.Choices.FirstOrDefault()?.Message?.Content?.Trim()
                ?? throw new InvalidOperationException("LLM returned no text");
        }
    }

    private static bool IsTransient(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError or
            HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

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
