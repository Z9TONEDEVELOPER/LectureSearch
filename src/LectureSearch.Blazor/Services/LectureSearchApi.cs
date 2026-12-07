using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.JSInterop;

namespace LectureSearch.Blazor.Services;

public sealed class LectureSearchApi
{
    private readonly HttpClient _http;
    private readonly IJSRuntime _js;
    private bool _tokenLoaded;
    private string? _refreshToken;
    private DateTimeOffset? _accessTokenExpiresAt;

    public LectureSearchApi(HttpClient http, IJSRuntime js)
    {
        _http = http;
        _js = js;
    }

    public string? AccessToken { get; private set; }
    public Uri BaseAddress => _http.BaseAddress!;
    public bool IsAuthenticated => !string.IsNullOrWhiteSpace(AccessToken);
    public event Action? AuthenticationChanged;

    public async Task SetTokensAsync(string accessToken, string refreshToken, DateTimeOffset expiresAt)
    {
        AccessToken = accessToken;
        _refreshToken = refreshToken;
        _accessTokenExpiresAt = expiresAt;
        _tokenLoaded = true;
        await _js.InvokeVoidAsync("sessionStorage.setItem", "lectureSearch.accessToken", accessToken);
        await _js.InvokeVoidAsync("sessionStorage.setItem", "lectureSearch.refreshToken", refreshToken);
        await _js.InvokeVoidAsync("sessionStorage.setItem", "lectureSearch.accessTokenExpiresAt", expiresAt.ToString("O"));
        AuthenticationChanged?.Invoke();
    }

    public async Task ClearTokenAsync()
    {
        AccessToken = null;
        _refreshToken = null;
        _accessTokenExpiresAt = null;
        _tokenLoaded = true;
        await _js.InvokeVoidAsync("sessionStorage.removeItem", "lectureSearch.accessToken");
        await _js.InvokeVoidAsync("sessionStorage.removeItem", "lectureSearch.refreshToken");
        await _js.InvokeVoidAsync("sessionStorage.removeItem", "lectureSearch.accessTokenExpiresAt");
        AuthenticationChanged?.Invoke();
    }

    public async Task<HttpResponseMessage> RegisterAsync(string email, string password) =>
        await _http.PostAsJsonAsync("api/v1/auth/register", new { email, password, displayName = "" });

    public async Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        await _http.PostAsJsonAsync("api/v1/auth/login", new { email, password });

    public async Task<string> GetAsync(string path)
    {
        using var response = await SendAuthenticatedAsync(() => new HttpRequestMessage(HttpMethod.Get, path));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    public Task<HttpResponseMessage> GetResponseAsync(string path, CancellationToken ct = default) =>
        SendAuthenticatedAsync(() => new HttpRequestMessage(HttpMethod.Get, path), ct);

    public Task<HttpResponseMessage> DeleteAsync(string path) =>
        SendAuthenticatedAsync(() => new HttpRequestMessage(HttpMethod.Delete, path));

    public Task<HttpResponseMessage> PostAsync<T>(string path, T body) =>
        SendAuthenticatedAsync(() =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
            return request;
        });

    public Task<HttpResponseMessage> PutAsync<T>(string path, T body) =>
        SendAuthenticatedAsync(() =>
        {
            var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
            return request;
        });

    public Task<HttpResponseMessage> UploadAsync(MultipartFormDataContent content) =>
        SendAuthenticatedAsync(() => new HttpRequestMessage(HttpMethod.Post, "api/v1/videos") { Content = content });

    public async Task<HttpResponseMessage> ImportFromUrlAsync(
        string url, string? title, string? description, bool deleteAfterProcessing = false)
    {
        return await PostAsync("api/v1/videos/import", new { url, title, description, deleteAfterProcessing });
    }

    public async Task LogoutAsync()
    {
        await EnsureTokenAsync();
        try
        {
            if (IsAuthenticated && !string.IsNullOrWhiteSpace(_refreshToken))
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/auth/logout")
                {
                    Content = JsonContent.Create(new { refreshToken = _refreshToken })
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
                using var response = await _http.SendAsync(request);
            }
        }
        finally
        {
            await ClearTokenAsync();
        }
    }

    public Task RestoreSessionAsync() => EnsureTokenAsync();

    private async Task EnsureTokenAsync()
    {
        if (!_tokenLoaded)
        {
            AccessToken = await _js.InvokeAsync<string?>("sessionStorage.getItem", "lectureSearch.accessToken");
            _refreshToken = await _js.InvokeAsync<string?>("sessionStorage.getItem", "lectureSearch.refreshToken");
            var expiresAt = await _js.InvokeAsync<string?>("sessionStorage.getItem", "lectureSearch.accessTokenExpiresAt");
            if (DateTimeOffset.TryParse(expiresAt, out var parsedExpiresAt))
                _accessTokenExpiresAt = parsedExpiresAt;
            _tokenLoaded = true;
            AuthenticationChanged?.Invoke();
        }

        if (IsAuthenticated && _accessTokenExpiresAt <= DateTimeOffset.UtcNow.AddSeconds(30))
            await RefreshAccessTokenAsync();
    }

    private async Task<HttpResponseMessage> SendAuthenticatedAsync(
        Func<HttpRequestMessage> createRequest, CancellationToken ct = default)
    {
        await EnsureTokenAsync();
        using var request = createRequest();
        if (IsAuthenticated)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);

        var response = await _http.SendAsync(request, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized &&
            request.Content is not MultipartFormDataContent &&
            !string.IsNullOrWhiteSpace(_refreshToken))
        {
            response.Dispose();
            await RefreshAccessTokenAsync(ct);
            if (IsAuthenticated)
            {
                using var retry = createRequest();
                retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
                response = await _http.SendAsync(retry, ct);
            }
            else
            {
                return new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized);
            }
        }

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            await ClearTokenAsync();
        return response;
    }

    private async Task RefreshAccessTokenAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_refreshToken))
        {
            await ClearTokenAsync();
            return;
        }

        using var response = await _http.PostAsJsonAsync(
            "api/v1/auth/refresh", new { refreshToken = _refreshToken }, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            await ClearTokenAsync();
            return;
        }
        if (!response.IsSuccessStatusCode) return;

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        var accessToken = root.GetProperty("accessToken").GetString();
        var refreshToken = root.GetProperty("refreshToken").GetString();
        var expiresAt = root.GetProperty("accessTokenExpiresAt").GetDateTimeOffset();
        if (string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(refreshToken))
            throw new InvalidOperationException("The authentication service returned incomplete refreshed tokens.");
        await SetTokensAsync(accessToken, refreshToken, expiresAt);
    }
}
