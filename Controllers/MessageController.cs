using Microsoft.AspNetCore.Mvc;
using ConversationOrchestrator.Services;
using ConversationOrchestrator.Models;

namespace ConversationOrchestrator.Controllers;

/// <summary>
/// Core message endpoint — the brain of VitalLink.
/// POST /api/message — handles all incoming messages from any channel.
/// </summary>
[Route("api")]
[ApiController]
public class MessageController : ControllerBase
{
    private readonly VitalLinkAIEngine _aiEngine;
    private readonly DataStore _dataStore;
    private readonly ChannelService _channelService;
    private readonly ILogger<MessageController> _logger;

    public MessageController(VitalLinkAIEngine aiEngine, DataStore dataStore, ChannelService channelService, ILogger<MessageController> logger)
    {
        _aiEngine = aiEngine;
        _dataStore = dataStore;
        _channelService = channelService;
        _logger = logger;
    }

    /// <summary>
    /// POST /api/message — Main endpoint for all channels
    /// </summary>
    [HttpPost("message")]
    public async Task<IActionResult> Message([FromBody] MessageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest(new { error = "Message is required" });

        var userId = request.UserId ?? Guid.NewGuid().ToString();
        var conversationId = request.ConversationId ?? Guid.NewGuid().ToString();
        var channel = request.Channel ?? "web";

        // Ensure user and conversation exist
        _dataStore.GetOrCreateUser(userId);
        _dataStore.GetOrCreateConversation(conversationId, userId);

        // Detect channel switch commands
        var lowerMsg = request.Message.ToLowerInvariant();
        if (lowerMsg.Contains("switch to sms") || lowerMsg.Contains("switch to whatsapp") || lowerMsg.Contains("switch to voice"))
        {
            var newChannel = lowerMsg.Contains("sms") ? "sms" : lowerMsg.Contains("whatsapp") ? "whatsapp" : "voice";
            _aiEngine.SwitchChannel(conversationId, newChannel);
            channel = newChannel;
        }

        try
        {
            var response = await _aiEngine.ProcessMessageAsync(conversationId, userId, request.Message.Trim(), channel);

            // If channel is SMS and a phone number is provided, send real SMS
            SmsDeliveryResult? smsResult = null;
            if (channel == "sms" && !string.IsNullOrEmpty(request.PhoneNumber))
            {
                try
                {
                    smsResult = await _channelService.SendSmsAsync(request.PhoneNumber, response.Reply);
                    _logger.LogInformation("SMS delivery to {Phone}: {Status}", request.PhoneNumber, smsResult.Success ? "sent" : "failed");
                }
                catch (Exception smsEx)
                {
                    _logger.LogWarning(smsEx, "SMS sending failed but AI response still returned");
                    smsResult = new SmsDeliveryResult { Success = false, To = request.PhoneNumber, ErrorMessage = smsEx.Message };
                }
            }

            return Ok(new
            {
                response.ConversationId,
                response.Reply,
                response.Channel,
                smsDelivery = smsResult
            });
        }
        catch (InvalidOperationException ex)
        {
            return Ok(new AIResponse
            {
                ConversationId = conversationId,
                Reply = "⚠️ System configuration error: " + ex.Message,
                Channel = channel
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing message");
            return Ok(new AIResponse
            {
                ConversationId = conversationId,
                Reply = "⚠️ I'm having trouble connecting right now. Please try again shortly or call MTN Customer Care at 180 (free from MTN).",
                Channel = channel
            });
        }
    }

    /// <summary>
    /// GET /api/conversation/{id} — Get conversation history
    /// </summary>
    [HttpGet("conversation/{conversationId}")]
    public IActionResult GetConversation(string conversationId)
    {
        var conv = _dataStore.GetConversation(conversationId);
        if (conv == null) return NotFound(new { error = "Conversation not found" });
        return Ok(conv);
    }

    /// <summary>
    /// GET /api/sessions/{userId} — Get all sessions for a user (like ChatGPT sidebar)
    /// </summary>
    [HttpGet("sessions/{userId}")]
    public IActionResult GetUserSessions(string userId)
    {
        var sessions = _dataStore.GetUserConversations(userId)
            .OrderByDescending(c => c.LastActivityAt)
            .Select(c => new
            {
                c.Id,
                title = c.Title ?? (c.Messages.FirstOrDefault(m => m.Sender == "user")?.Content is string first
                    ? (first.Length > 50 ? first[..50] + "..." : first)
                    : "New Chat"),
                c.CurrentChannel,
                messageCount = c.Messages.Count,
                c.CreatedAt,
                c.LastActivityAt
            });
        return Ok(sessions);
    }
}

public class MessageRequest
{
    public string? UserId { get; set; }
    public string? ConversationId { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? Channel { get; set; }
    public string? PhoneNumber { get; set; }
}
