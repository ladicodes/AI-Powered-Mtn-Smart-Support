using Microsoft.AspNetCore.Mvc;
using ConversationOrchestrator.Services;

namespace ConversationOrchestrator.Controllers;

[Route("api/chat")]
[ApiController]
public class ChatController : ControllerBase
{
    private readonly AzureOpenAIService _aiService;

    public ChatController(AzureOpenAIService aiService)
    {
        _aiService = aiService;
    }

    [HttpPost]
    public async Task<IActionResult> Chat([FromBody] ChatRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest(new { error = "Message is required" });

        var conversationId = request.ConversationId ?? Guid.NewGuid().ToString();
        var channel = request.Channel ?? "web";
        var message = request.Message.Trim();
        var lowerMessage = message.ToLowerInvariant();

        // Detect channel switch commands
        string? channelSwitch = null;
        if (lowerMessage.Contains("switch to sms"))
        {
            channelSwitch = "sms";
            _aiService.UpdateChannel(conversationId, "SMS");
        }
        else if (lowerMessage.Contains("switch to whatsapp"))
        {
            channelSwitch = "whatsapp";
            _aiService.UpdateChannel(conversationId, "WhatsApp");
        }
        else if (lowerMessage.Contains("call me"))
        {
            channelSwitch = "voice";
            _aiService.UpdateChannel(conversationId, "Voice");
        }

        try
        {
            var response = await _aiService.GetResponseAsync(conversationId, message, channel);

            return Ok(new ChatResponse
            {
                ConversationId = conversationId,
                Reply = response,
                Channel = channelSwitch ?? channel,
                ChannelSwitched = channelSwitch != null
            });
        }
        catch (InvalidOperationException ex)
        {
            return Ok(new ChatResponse
            {
                ConversationId = conversationId,
                Reply = "Configuration error: " + ex.Message,
                Channel = channel,
                ChannelSwitched = false
            });
        }
        catch (Exception ex)
        {
            return Ok(new ChatResponse
            {
                ConversationId = conversationId,
                Reply = "Error connecting to AI service: " + ex.Message,
                Channel = channel,
                ChannelSwitched = false
            });
        }
    }
}

public class ChatRequest
{
    public string? ConversationId { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? Channel { get; set; }
}

public class ChatResponse
{
    public string ConversationId { get; set; } = string.Empty;
    public string Reply { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public bool ChannelSwitched { get; set; }
}
