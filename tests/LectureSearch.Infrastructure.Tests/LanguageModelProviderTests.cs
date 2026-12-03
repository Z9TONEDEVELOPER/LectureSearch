using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using LectureSearch.Infrastructure.AI;

namespace LectureSearch.Infrastructure.Tests;

public sealed class LanguageModelProviderTests
{
    [Fact]
    public async Task GigaChat_provider_fetches_and_reuses_oauth_token()
    {
        var handler = new GigaChatHandler();
        using var http = new HttpClient(handler);
        var tokens = new GigaChatOAuthTokenProvider(http, "client-id", "client-secret", "GIGACHAT_API_PERS",
            new Uri("https://oauth.test/token"));
        var service = new OpenAiCompatibleLanguageModelService(http, "https://api.test/v1", "GigaChat",
            accessTokenProvider: tokens.GetTokenAsync);

        var firstResponse = await service.GenerateAsync("First prompt");
        var secondResponse = await service.GenerateAsync("Second prompt");

        Assert.Equal("OK", firstResponse);
        Assert.Equal("OK", secondResponse);
        Assert.Equal(1, handler.TokenRequests);
        Assert.Equal(2, handler.ChatRequests);
    }

    [Fact]
    public async Task OpenAi_compatible_provider_sends_api_key_as_bearer_token()
    {
        var handler = new OpenAiCompatibleHandler();
        using var http = new HttpClient(handler);
        var service = new OpenAiCompatibleLanguageModelService(http, "https://api.test/v1", "test-model", "test-api-key");

        var response = await service.GenerateAsync("Test prompt");

        Assert.Equal("OK", response);
        Assert.Equal("Bearer", handler.Authorization?.Scheme);
        Assert.Equal("test-api-key", handler.Authorization?.Parameter);
    }

    [Fact]
    public async Task OpenAi_compatible_provider_retries_transient_server_errors()
    {
        var handler = new RetryHandler();
        using var http = new HttpClient(handler);
        var service = new OpenAiCompatibleLanguageModelService(http, "https://api.test/v1", "test-model");

        var response = await service.GenerateAsync("Test prompt");

        Assert.Equal("OK", response);
        Assert.Equal(2, handler.Requests);
    }

    private sealed class OpenAiCompatibleHandler : HttpMessageHandler
    {
        public AuthenticationHeaderValue? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization;
            return Task.FromResult(ChatResponse());
        }
    }

    private sealed class GigaChatHandler : HttpMessageHandler
    {
        public int TokenRequests { get; private set; }
        public int ChatRequests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri?.AbsolutePath == "/token")
            {
                TokenRequests++;
                Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
                Assert.Equal(Convert.ToBase64String(Encoding.UTF8.GetBytes("client-id:client-secret")),
                    request.Headers.Authorization?.Parameter);
                Assert.True(request.Headers.Contains("RqUID"));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new
                    {
                        access_token = "test-access-token",
                        expires_at = DateTimeOffset.UtcNow.AddMinutes(20).ToUnixTimeMilliseconds()
                    })
                });
            }

            ChatRequests++;
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("test-access-token", request.Headers.Authorization?.Parameter);
            return Task.FromResult(ChatResponse());
        }
    }

    private sealed class RetryHandler : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(Requests == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : ChatResponse());
        }
    }

    private static HttpResponseMessage ChatResponse() => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new
        {
            choices = new[]
            {
                new { message = new { content = "OK" } }
            }
        })
    };
}
