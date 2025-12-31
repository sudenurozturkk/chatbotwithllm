using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ChatbotWithLlm.Core;

public enum ChatRole
{
    System,
    User,
    Assistant
}

public sealed class ChatMessage
{
    public ChatRole Role { get; init; }
    public string Content { get; init; }
    public DateTimeOffset CreatedAt { get; init; }

    public ChatMessage(ChatRole role, string content, DateTimeOffset? createdAt = null)
    {
        Role = role;
        Content = content;
        CreatedAt = createdAt ?? DateTimeOffset.UtcNow;
    }
}

public interface IChatService
{
    Task<ChatMessage> SendAsync(
        IReadOnlyList<ChatMessage> history,
        string newUserMessage,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// LLM ile sohbeti yöneten servis. OpenRouterLlmClient gibi bir ILlmApiClient kullanır.
/// </summary>
public sealed class ChatService : IChatService
{
    private readonly ILlmApiClient _llmClient;

    public ChatService(ILlmApiClient llmClient)
    {
        _llmClient = llmClient;
    }

    public async Task<ChatMessage> SendAsync(
        IReadOnlyList<ChatMessage> history,
        string newUserMessage,
        CancellationToken cancellationToken = default)
    {
        var fullHistory = new List<ChatMessage>(history)
        {
            new(ChatRole.User, newUserMessage)
        };

        var content = await _llmClient.CompleteChatAsync(fullHistory, cancellationToken);
        return new ChatMessage(ChatRole.Assistant, content);
    }
}
