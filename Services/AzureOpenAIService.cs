using Azure;
using Azure.AI.OpenAI;
using OpenAI.Chat;
using System.ClientModel;
using System.Collections.Concurrent;

namespace ConversationOrchestrator.Services;

public class AzureOpenAIService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<AzureOpenAIService> _logger;
    private readonly ConcurrentDictionary<string, List<ChatMessage>> _conversationHistories = new();
    private AzureOpenAIClient? _activeClient;
    private string? _activeDeployment;

    // Deployment names to try (common Azure AI Foundry naming patterns)
    private static readonly string[] DeploymentCandidates = new[]
    {
        "gpt-4o-mini",
        "gpt-4o",
        "gpt-35-turbo",
        "gpt-35-turbo-16k",
        "gpt-4",
        "gpt-4-turbo",
    };

    public AzureOpenAIService(IConfiguration configuration, ILogger<AzureOpenAIService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    private record EndpointConfig(string Endpoint, string ApiKey);

    private IEnumerable<EndpointConfig> GetEndpoints()
    {
        // Primary: East US 2
        var ep1 = _configuration["AzureOpenAI:Endpoint"];
        var key1 = _configuration["AzureOpenAI:ApiKey"];
        if (!string.IsNullOrEmpty(ep1) && !string.IsNullOrEmpty(key1))
            yield return new EndpointConfig(ep1, key1);

        // Fallback: Sweden Central
        var ep2 = _configuration["AzureOpenAI_Sweden:Endpoint"];
        var key2 = _configuration["AzureOpenAI_Sweden:ApiKey"];
        if (!string.IsNullOrEmpty(ep2) && !string.IsNullOrEmpty(key2))
            yield return new EndpointConfig(ep2, key2);
    }

    private async Task<(AzureOpenAIClient client, string deployment)> DiscoverWorkingDeploymentAsync()
    {
        // If we already found a working combo, return it
        if (_activeClient != null && _activeDeployment != null)
            return (_activeClient, _activeDeployment);

        var configuredDeployment = _configuration["AzureOpenAI:DeploymentName"];
        
        foreach (var endpoint in GetEndpoints())
        {
            var client = new AzureOpenAIClient(
                new Uri(endpoint.Endpoint),
                new AzureKeyCredential(endpoint.ApiKey));

            // Try configured name first, then candidates
            var names = configuredDeployment != null
                ? new[] { configuredDeployment }.Concat(DeploymentCandidates).Distinct()
                : DeploymentCandidates;

            foreach (var name in names)
            {
                try
                {
                    _logger.LogInformation("Trying deployment '{Deployment}' on {Endpoint}...", name, endpoint.Endpoint);
                    var chatClient = client.GetChatClient(name);
                    var testMessages = new List<ChatMessage> { new UserChatMessage("hi") };
                    await chatClient.CompleteChatAsync(testMessages);

                    _logger.LogInformation("Found working deployment: '{Deployment}' on {Endpoint}", name, endpoint.Endpoint);
                    _activeClient = client;
                    _activeDeployment = name;
                    return (client, name);
                }
                catch (ClientResultException ex) when (ex.Message.Contains("DeploymentNotFound"))
                {
                    _logger.LogWarning("Deployment '{Deployment}' not found on {Endpoint}", name, endpoint.Endpoint);
                    continue;
                }
            }
        }

        throw new InvalidOperationException(
            "No working Azure OpenAI deployment found. Please check your Azure AI Foundry portal " +
            "and set the correct DeploymentName in appsettings.json under AzureOpenAI:DeploymentName.");
    }

    public async Task<string> GetResponseAsync(string conversationId, string userMessage, string currentChannel)
    {
        if (!_conversationHistories.TryGetValue(conversationId, out var history))
        {
            history = new List<ChatMessage>
            {
                new SystemChatMessage(
                    "You are a helpful Conversation Orchestrator Bot powered by Azure AI Foundry. " +
                    "You help users across multiple channels: Voice, SMS, and WhatsApp. " +
                    "When a user asks to switch channels, acknowledge the switch and let them know " +
                    "the conversation will continue seamlessly on the new channel. " +
                    "Key capabilities: 'switch to sms' transitions conversation to SMS, " +
                    "'switch to whatsapp' transitions to WhatsApp, 'call me' initiates a voice call, " +
                    "and general questions are answered using your AI knowledge. " +
                    "Always be concise, helpful, and maintain conversation context across channels. " +
                    "Current channel: " + currentChannel)
            };
            _conversationHistories[conversationId] = history;
        }

        history.Add(new UserChatMessage(userMessage));

        var (client, deployment) = await DiscoverWorkingDeploymentAsync();
        var chatClient = client.GetChatClient(deployment);
        ChatCompletion completion = await chatClient.CompleteChatAsync(history);
        var responseText = completion.Content[0].Text;

        history.Add(new AssistantChatMessage(responseText));

        // Keep history manageable (last 20 messages + system prompt)
        if (history.Count > 21)
        {
            var systemMsg = history[0];
            history.RemoveRange(1, history.Count - 20);
            history[0] = systemMsg;
        }

        return responseText;
    }

    public void UpdateChannel(string conversationId, string newChannel)
    {
        if (_conversationHistories.TryGetValue(conversationId, out var history) && history.Count > 0)
        {
            history[0] = new SystemChatMessage(
                "You are a helpful Conversation Orchestrator Bot powered by Azure AI Foundry. " +
                "You help users across multiple channels: Voice, SMS, and WhatsApp. " +
                "The user just switched channels. Maintain full conversation context. " +
                "Current channel: " + newChannel);
        }
    }
}
