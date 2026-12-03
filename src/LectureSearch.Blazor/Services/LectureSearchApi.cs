using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace LectureSearch.Blazor.Services;

public sealed class LectureSearchApi
{
    private readonly HttpClient _http;

    public LectureSearchApi(HttpClient http) => _http = http;

    public string? AccessToken { get; private set; }

    public void SetToken(string token)
    {
        AccessToken = token;
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public async Task<HttpResponseMessage> RegisterAsync(string email, string password) =>
        await _http.PostAsJsonAsync("api/v1/auth/register", new { email, password, displayName = "" });

    public async Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        await _http.PostAsJsonAsync("api/v1/auth/login", new { email, password });

    public async Task<string> GetAsync(string path) => await _http.GetStringAsync(path);

    public async Task<HttpResponseMessage> PostAsync<T>(string path, T body) =>
        await _http.PostAsJsonAsync(path, body);

    public async Task<HttpResponseMessage> UploadAsync(MultipartFormDataContent content) =>
        await _http.PostAsync("api/v1/videos", content);
}
