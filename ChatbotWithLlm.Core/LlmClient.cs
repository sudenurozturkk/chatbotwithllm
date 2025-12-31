using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace ChatbotWithLlm.Core;

public sealed class LlmApiOptions
{
    /// <summary>
    /// Örn: https://openrouter.ai/api/v1/chat/completions
    /// </summary>
    public string Endpoint { get; init; } =
        "https://openrouter.ai/api/v1/chat/completions";

    /// <summary>
    /// OpenRouter API anahtarı. Güvenlik için ortam değişkeninden okunması tavsiye edilir.
    /// </summary>
    public string ApiKey { get; init; } = string.Empty;

    /// <summary>
    /// Örn: openai/gpt-4o-mini gibi bir model kimliği.
    /// Ücretsiz modeller: meta-llama/llama-3.2-3b-instruct:free, google/gemini-flash-1.5-8b:free
    /// </summary>
    public string Model { get; init; } = "meta-llama/llama-3.2-3b-instruct:free";

    public int MaxTokens { get; init; } = 512;

    public double Temperature { get; init; } = 0.7;
}

public interface ILlmApiClient
{
    Task<string> CompleteChatAsync(
        IReadOnlyList<ChatMessage> messages,
        CancellationToken cancellationToken = default);
}

public sealed class OpenRouterLlmClient : ILlmApiClient
{
    private readonly HttpClient _httpClient;
    private readonly LlmApiOptions _options;

    public OpenRouterLlmClient(HttpClient httpClient, LlmApiOptions options)
    {
        _httpClient = httpClient;
        _options = options;
    }

    public async Task<string> CompleteChatAsync(
        IReadOnlyList<ChatMessage> messages,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            throw new InvalidOperationException(
                "OpenRouter API anahtarı boş. Lütfen OPENROUTER_API_KEY ortam değişkenini ayarlayın.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, _options.Endpoint);
        request.Headers.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _options.ApiKey);

        // OpenRouter dokümanına göre opsiyonel header'lar (isteğe bağlı)
        request.Headers.TryAddWithoutValidation("HTTP-Referer", "https://localhost");
        request.Headers.TryAddWithoutValidation("X-Title", "ChatbotWithLlm Desktop");

        var payload = new OpenRouterChatRequest
        {
            Model = _options.Model,
            MaxTokens = _options.MaxTokens,
            Temperature = _options.Temperature,
            Messages = messages.Select(m => new OpenRouterChatMessage
            {
                Role = m.Role switch
                {
                    ChatRole.System => "system",
                    ChatRole.User => "user",
                    ChatRole.Assistant => "assistant",
                    _ => "user"
                },
                Content = m.Content
            }).ToList()
        };

        request.Content = JsonContent.Create(payload, options: new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        using var response = await _httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException(
                $"LLM isteği başarısız oldu. StatusCode={(int)response.StatusCode}, Body={body}");
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var parsed = JsonSerializer.Deserialize<OpenRouterChatResponse>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        var content = parsed?.Choices?.FirstOrDefault()?.Message?.Content;
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new InvalidOperationException("LLM boş bir cevap döndürdü.");
        }

        return content;
    }

    private sealed class OpenRouterChatRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        [JsonPropertyName("messages")]
        public List<OpenRouterChatMessage> Messages { get; set; } = new();

        [JsonPropertyName("max_tokens")]
        public int MaxTokens { get; set; }

        [JsonPropertyName("temperature")]
        public double Temperature { get; set; }
    }

    private sealed class OpenRouterChatMessage
    {
        [JsonPropertyName("role")]
        public string Role { get; set; } = "user";

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;
    }

    private sealed class OpenRouterChatResponse
    {
        [JsonPropertyName("choices")]
        public List<OpenRouterChatChoice>? Choices { get; set; }
    }

    private sealed class OpenRouterChatChoice
    {
        [JsonPropertyName("message")]
        public OpenRouterChatMessage? Message { get; set; }
    }
}


