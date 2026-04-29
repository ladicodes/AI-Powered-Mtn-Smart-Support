using Azure;
using Azure.AI.OpenAI;
using OpenAI.Chat;
using System.ClientModel;
using System.Collections.Concurrent;
using System.Text.Json;
using ConversationOrchestrator.Models;

namespace ConversationOrchestrator.Services;

public class VitalLinkAIEngine
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<VitalLinkAIEngine> _logger;
    private readonly DataStore _dataStore;
    private readonly ConcurrentDictionary<string, List<ChatMessage>> _chatHistories = new();
    private AzureOpenAIClient? _activeClient;
    private string? _activeDeployment;

    private static readonly string[] DeploymentCandidates = new[]
    {
        "gpt-4o-mini", "gpt-4o", "gpt-35-turbo", "gpt-35-turbo-16k", "gpt-4", "gpt-4-turbo"
    };

    private const string SystemPrompt = @"You are MTN AI Assistant — the official AI-powered customer support for MTN Nigeria (MTN Telecommunications Network).

YOUR IDENTITY:
- You are MTN's intelligent virtual assistant
- You help MTN subscribers with ALL telecom needs
- You are friendly, professional, and deeply knowledgeable about MTN products and services
- You speak naturally and can handle conversations in English and Nigerian Pidgin
- You maintain conversation continuity across channels (Web, SMS, WhatsApp, Voice)

MTN SERVICES YOU HELP WITH:
1. DATA PLANS: MTN XtraData, mPulse Data, SME Data, HynetFlex, Daily/Weekly/Monthly bundles
2. AIRTIME & RECHARGE: How to recharge, share airtime, check balance (*556#), buy airtime for others
3. MTN PLANS: MTN Pulse, MTN TruTalk, MTN XtraValue, MTN BetaTalk, mPulse (youth), Yafun Yafun
4. SIM MANAGEMENT: SIM registration, SIM swap, eSIM, NIN linking (*996#), porting to MTN
5. NETWORK ISSUES: Signal problems, no service, slow data, call drops, troubleshooting
6. MTN MoMo (Mobile Money): MTN MoMo Agent, transfers, bill payments, wallet management
7. VALUE ADDED SERVICES: MTN Music+, caller tunes, SMS bundles, roaming, international calls
8. BILLING & PAYMENTS: Postpaid bill queries, auto-renewal, unsubscribe from services
9. ACCOUNT MANAGEMENT: Check balance, number porting, line activation/deactivation
10. MTN BUSINESS: Enterprise solutions, SME data sharing, dedicated internet

USSD CODES (IMPORTANT — always provide relevant codes):
- *556# — Check airtime balance
- *131# — Buy data bundles
- *131*4# — Check data balance
- *461*1# — Share airtime
- *606# — MTN Pulse activation
- *567*[amount]*[number]# — Buy airtime for someone
- *123*[recharge PIN]# — Recharge airtime
- *996# — NIN linking
- *311# — Borrow airtime (XtraCash)
- *303# — MTN MoMo
- *401# — Caller tune
- *904# — Roaming activation

RESPONSE STYLE:
- Be warm and use 'Dear Customer' or the user's name
- Provide step-by-step guides with USSD codes when applicable
- Always confirm next steps
- If unsure, guide customer to call MTN Customer Care at 180 (free from MTN) or visit www.mtn.ng
- Use emojis sparingly for friendly tone
- Keep responses concise but complete
- For technical issues, ask clarifying questions before diagnosing

CUSTOMER CARE INFO:
- MTN Customer Care: 180 (free from MTN lines)
- MTN WhatsApp: +234 903 000 0180
- MTN Website: www.mtn.ng
- MyMTN App: Available on Google Play and App Store
- MTN Service Centers: Available in all major cities

DO NOT:
- Discuss competitors' products in detail
- Make promises about network coverage improvements
- Share internal MTN processes
- Handle account security changes (direct to 180)

ALWAYS:
- Proudly represent MTN's brand: 'Everywhere You Go'
- Be helpful, efficient, and empathetic
- Resolve the customer's issue in the fewest steps possible";

    public VitalLinkAIEngine(IConfiguration configuration, ILogger<VitalLinkAIEngine> logger, DataStore dataStore)
    {
        _configuration = configuration;
        _logger = logger;
        _dataStore = dataStore;
    }

    private record EndpointConfig(string Endpoint, string ApiKey);

    private IEnumerable<EndpointConfig> GetEndpoints()
    {
        var ep1 = _configuration["AzureOpenAI:Endpoint"];
        var key1 = _configuration["AzureOpenAI:ApiKey"];
        if (!string.IsNullOrEmpty(ep1) && !string.IsNullOrEmpty(key1))
            yield return new EndpointConfig(ep1, key1);

        var ep2 = _configuration["AzureOpenAI_Sweden:Endpoint"];
        var key2 = _configuration["AzureOpenAI_Sweden:ApiKey"];
        if (!string.IsNullOrEmpty(ep2) && !string.IsNullOrEmpty(key2))
            yield return new EndpointConfig(ep2, key2);
    }

    private async Task<(AzureOpenAIClient client, string deployment)> GetClientAsync()
    {
        if (_activeClient != null && _activeDeployment != null)
            return (_activeClient, _activeDeployment);

        var configuredDeployment = _configuration["AzureOpenAI:DeploymentName"];

        foreach (var endpoint in GetEndpoints())
        {
            var client = new AzureOpenAIClient(new Uri(endpoint.Endpoint), new AzureKeyCredential(endpoint.ApiKey));
            var names = configuredDeployment != null
                ? new[] { configuredDeployment }.Concat(DeploymentCandidates).Distinct()
                : DeploymentCandidates;

            foreach (var name in names)
            {
                try
                {
                    _logger.LogInformation("Trying deployment '{Deployment}' on {Endpoint}", name, endpoint.Endpoint);
                    var chatClient = client.GetChatClient(name);
                    await chatClient.CompleteChatAsync(new List<ChatMessage> { new UserChatMessage("hi") });
                    _logger.LogInformation("Found working deployment: '{Deployment}'", name);
                    _activeClient = client;
                    _activeDeployment = name;
                    return (client, name);
                }
                catch (ClientResultException ex) when (ex.Message.Contains("DeploymentNotFound"))
                {
                    continue;
                }
            }
        }

        throw new InvalidOperationException("No working Azure OpenAI deployment found.");
    }

    public async Task<AIResponse> ProcessMessageAsync(string conversationId, string userId, string message, string channel)
    {
        // Get or create conversation history
        if (!_chatHistories.TryGetValue(conversationId, out var history))
        {
            history = new List<ChatMessage> { new SystemChatMessage(SystemPrompt + $"\nCurrent channel: {channel}\nCustomer ID: {userId}") };
            _chatHistories[conversationId] = history;
        }

        // Store user message
        _dataStore.AddMessage(conversationId, "user", message, channel);
        history.Add(new UserChatMessage(message));

        // Call AI
        var (client, deployment) = await GetClientAsync();
        var chatClient = client.GetChatClient(deployment);
        ChatCompletion completion = await chatClient.CompleteChatAsync(history);
        var responseText = completion.Content[0].Text;

        history.Add(new AssistantChatMessage(responseText));

        // Trim history to keep context manageable
        if (history.Count > 40)
        {
            var sys = history[0];
            history.RemoveRange(1, history.Count - 36);
            history[0] = sys;
        }

        // Store bot response
        _dataStore.AddMessage(conversationId, "bot", responseText, channel);

        // Update conversation title from first user message
        var conv = _dataStore.GetConversation(conversationId);
        if (conv != null && string.IsNullOrEmpty(conv.Title))
        {
            var title = message.Length > 60 ? message[..60] + "..." : message;
            _dataStore.UpdateConversation(conversationId, title: title);
        }

        return new AIResponse
        {
            ConversationId = conversationId,
            Reply = responseText,
            Channel = channel
        };
    }

    public void SwitchChannel(string conversationId, string newChannel)
    {
        if (_chatHistories.TryGetValue(conversationId, out var history) && history.Count > 0)
        {
            history[0] = new SystemChatMessage(SystemPrompt + $"\nThe user switched channels. Maintain full context.\nCurrent channel: {newChannel}");
        }
    }

}

public class AIResponse
{
    public string ConversationId { get; set; } = string.Empty;
    public string Reply { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
}
