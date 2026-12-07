using LectureSearch.Application.Abstractions.AI;
using Microsoft.Extensions.Configuration;

namespace LectureSearch.Infrastructure.AI;

public static class LanguageModelServiceFactory
{
    private const string DefaultGigaChatEndpoint = "https://gigachat.devices.sberbank.ru/api/v1";
    private const string DefaultGigaChatTokenEndpoint = "https://ngw.devices.sberbank.ru:9443/api/v2/oauth";

    public static bool TryGetUserProviderEndpoint(string provider, out string endpoint)
    {
        endpoint = provider.Trim().ToLowerInvariant() switch
        {
            "gemini" => "https://generativelanguage.googleapis.com/v1beta/openai",
            "qwen" => "https://dashscope-intl.aliyuncs.com/compatible-mode/v1",
            "openai" => "https://api.openai.com/v1",
            "openrouter" => "https://openrouter.ai/api/v1",
            _ => ""
        };
        return endpoint.Length > 0;
    }

    public static ILanguageModelService CreateUserConfigured(string provider, string model, string apiKey, HttpClient http)
    {
        if (!TryGetUserProviderEndpoint(provider, out var endpoint))
            throw new InvalidOperationException("The selected language model provider is not supported.");
        return new OpenAiCompatibleLanguageModelService(http, endpoint, model, apiKey);
    }

    public static ILanguageModelService? Create(IConfiguration configuration, HttpClient http)
    {
        var provider = configuration["LLM:Provider"] ?? "OpenAICompatible";
        var model = configuration["LLM:Model"];
        if (string.Equals(provider, "GigaChat", StringComparison.OrdinalIgnoreCase))
        {
            var clientId = configuration["LLM:ClientId"];
            var clientSecret = configuration["LLM:ClientSecret"];
            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
                throw new InvalidOperationException("GigaChat requires LLM:ClientId and LLM:ClientSecret.");

            var tokenEndpoint = string.IsNullOrWhiteSpace(configuration["LLM:TokenEndpoint"])
                ? DefaultGigaChatTokenEndpoint
                : configuration["LLM:TokenEndpoint"]!;
            var gigaChatEndpoint = string.IsNullOrWhiteSpace(configuration["LLM:Endpoint"])
                ? DefaultGigaChatEndpoint
                : configuration["LLM:Endpoint"]!;
            var tokenProvider = new GigaChatOAuthTokenProvider(
                http, clientId, clientSecret,
                string.IsNullOrWhiteSpace(configuration["LLM:Scope"]) ? "GIGACHAT_API_PERS" : configuration["LLM:Scope"]!,
                new Uri(tokenEndpoint));
            return new OpenAiCompatibleLanguageModelService(
                http, gigaChatEndpoint,
                string.IsNullOrWhiteSpace(model) ? "GigaChat" : model,
                accessTokenProvider: tokenProvider.GetTokenAsync);
        }

        var endpoint = configuration["LLM:Endpoint"];
        if (string.IsNullOrWhiteSpace(endpoint))
            return null;

        return new OpenAiCompatibleLanguageModelService(http, endpoint, model ?? "local-model",
            configuration["LLM:ApiKey"]);
    }
}
