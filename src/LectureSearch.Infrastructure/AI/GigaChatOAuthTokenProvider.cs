using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;

namespace LectureSearch.Infrastructure.AI;

public sealed class GigaChatOAuthTokenProvider(
    HttpClient http,
    string clientId,
    string clientSecret,
    string scope,
    Uri? tokenEndpoint = null)
{
    private static readonly Uri DefaultTokenEndpoint = new("https://ngw.devices.sberbank.ru:9443/api/v2/oauth");
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly Uri _tokenEndpoint = tokenEndpoint ?? DefaultTokenEndpoint;
    private string? _accessToken;
    private DateTimeOffset _expiresAt;

    public async Task<string> GetTokenAsync(CancellationToken ct = default)
    {
        if (_accessToken is not null && _expiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
            return _accessToken;

        await _refreshLock.WaitAsync(ct);
        try
        {
            if (_accessToken is not null && _expiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
                return _accessToken;

            using var request = new HttpRequestMessage(HttpMethod.Post, _tokenEndpoint)
            {
                Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("scope", scope)])
            };
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{clientId}:{clientSecret}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
            request.Headers.Add("RqUID", Guid.NewGuid().ToString());

            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"GigaChat OAuth returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).",
                    null, response.StatusCode);

            var token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken: ct)
                ?? throw new InvalidOperationException("GigaChat OAuth returned an empty response.");
            if (string.IsNullOrWhiteSpace(token.AccessToken))
                throw new InvalidOperationException("GigaChat OAuth response did not contain an access token.");

            _accessToken = token.AccessToken;
            _expiresAt = token.ExpiresAt is > 0
                ? DateTimeOffset.FromUnixTimeMilliseconds(token.ExpiresAt.Value)
                : DateTimeOffset.UtcNow.AddMinutes(25);
            return _accessToken;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; init; }

        [JsonPropertyName("expires_at")]
        public long? ExpiresAt { get; init; }
    }
}
