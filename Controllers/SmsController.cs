using Microsoft.AspNetCore.Mvc;
using ConversationOrchestrator.Services;

namespace ConversationOrchestrator.Controllers;

/// <summary>
/// SMS endpoints for sending real SMS via Azure Communication Services
/// and receiving incoming SMS via webhook.
/// </summary>
[Route("api/sms")]
[ApiController]
public class SmsController : ControllerBase
{
    private readonly ChannelService _channelService;
    private readonly VitalLinkAIEngine _aiEngine;
    private readonly DataStore _dataStore;
    private readonly ILogger<SmsController> _logger;

    public SmsController(ChannelService channelService, VitalLinkAIEngine aiEngine, DataStore dataStore, ILogger<SmsController> logger)
    {
        _channelService = channelService;
        _aiEngine = aiEngine;
        _dataStore = dataStore;
        _logger = logger;
    }

    /// <summary>
    /// POST /api/sms/send — Send a direct SMS to a phone number
    /// </summary>
    [HttpPost("send")]
    public async Task<IActionResult> SendSms([FromBody] SendSmsRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.To))
            return BadRequest(new { error = "Phone number (to) is required" });
        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest(new { error = "Message is required" });

        var result = await _channelService.SendSmsAsync(request.To, request.Message);
        return Ok(result);
    }

    /// <summary>
    /// POST /api/sms/receive — Webhook for incoming SMS from Azure Communication Services.
    /// Configure this URL in Azure Portal > Communication Services > Events > EventGrid > SMS Received.
    /// </summary>
    [HttpPost("receive")]
    public async Task<IActionResult> ReceiveSms([FromBody] System.Text.Json.JsonElement body)
    {
        _logger.LogInformation("SMS webhook received: {Body}", body.ToString());

        // Handle EventGrid validation handshake
        if (body.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            var first = body[0];
            if (first.TryGetProperty("eventType", out var eventType) &&
                eventType.GetString() == "Microsoft.EventGrid.SubscriptionValidationEvent")
            {
                var validationCode = first.GetProperty("data").GetProperty("validationCode").GetString();
                return Ok(new { validationResponse = validationCode });
            }

            // Process SMS received events
            foreach (var evt in body.EnumerateArray())
            {
                if (evt.TryGetProperty("eventType", out var et) &&
                    et.GetString() == "Microsoft.Communication.SMSReceived")
                {
                    var data = evt.GetProperty("data");
                    var from = data.GetProperty("from").GetString() ?? "";
                    var message = data.GetProperty("message").GetString() ?? "";
                    var to = data.TryGetProperty("to", out var toEl) ? toEl.GetString() ?? "" : "";

                    _logger.LogInformation("Incoming SMS from {From}: {Message}", from, message);

                    // Use phone number as userId for SMS users
                    var userId = "sms-" + from.Replace("+", "");
                    var user = _dataStore.GetOrCreateUser(userId);

                    // Find or create conversation for this SMS user
                    var conversations = _dataStore.GetUserConversations(userId).ToList();
                    var conv = conversations.OrderByDescending(c => c.LastActivityAt).FirstOrDefault();
                    var conversationId = conv?.Id ?? Guid.NewGuid().ToString();
                    _dataStore.GetOrCreateConversation(conversationId, userId);

                    // Process through AI
                    var response = await _aiEngine.ProcessMessageAsync(conversationId, userId, message, "sms");

                    // Send reply back via SMS
                    if (!string.IsNullOrEmpty(from))
                    {
                        var smsResult = await _channelService.SendSmsAsync(from, response.Reply);
                        _logger.LogInformation("SMS reply sent to {From}: {Status}", from, smsResult.Success);
                    }
                }
            }
        }

        return Ok();
    }

    /// <summary>
    /// POST /api/sms/chat — Full chat via SMS: send a message, get AI reply, and SMS it back.
    /// Use this to test the full SMS flow from the browser.
    /// </summary>
    [HttpPost("chat")]
    public async Task<IActionResult> SmsChat([FromBody] SmsChatRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.PhoneNumber))
            return BadRequest(new { error = "phoneNumber is required (e.g. +2348012345678)" });
        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest(new { error = "message is required" });

        var userId = "sms-" + request.PhoneNumber.Replace("+", "");
        var conversationId = request.ConversationId ?? Guid.NewGuid().ToString();

        _dataStore.GetOrCreateUser(userId);
        _dataStore.GetOrCreateConversation(conversationId, userId);

        // Process through AI
        var response = await _aiEngine.ProcessMessageAsync(conversationId, userId, request.Message.Trim(), "sms");

        // Send the AI reply as a real SMS
        SmsDeliveryResult? smsResult = null;
        try
        {
            smsResult = await _channelService.SendSmsAsync(request.PhoneNumber, response.Reply);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SMS delivery failed");
            smsResult = new SmsDeliveryResult { Success = false, To = request.PhoneNumber, ErrorMessage = ex.Message };
        }

        return Ok(new
        {
            response.ConversationId,
            response.Reply,
            channel = "sms",
            smsDelivery = smsResult
        });
    }
}

public class SendSmsRequest
{
    public string To { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public class SmsChatRequest
{
    public string PhoneNumber { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? ConversationId { get; set; }
}
