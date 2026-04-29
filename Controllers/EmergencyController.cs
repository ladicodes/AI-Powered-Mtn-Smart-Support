using Microsoft.AspNetCore.Mvc;
using ConversationOrchestrator.Services;
using ConversationOrchestrator.Models;

namespace ConversationOrchestrator.Controllers;

/// <summary>
/// Emergency services endpoints — Java team integration points.
/// </summary>
[Route("api")]
[ApiController]
public class EmergencyController : ControllerBase
{
    private readonly DataStore _dataStore;
    private readonly ILogger<EmergencyController> _logger;

    public EmergencyController(DataStore dataStore, ILogger<EmergencyController> logger)
    {
        _dataStore = dataStore;
        _logger = logger;
    }

    // === USER ENDPOINTS ===

    /// <summary>POST /api/users — Register a user</summary>
    [HttpPost("users")]
    public IActionResult CreateUser([FromBody] CreateUserRequest request)
    {
        var user = _dataStore.CreateUser(request.Name, request.Phone, request.EmergencyContact);
        _logger.LogInformation("User created: {UserId} - {Name}", user.Id, user.Name);
        return Ok(user);
    }

    /// <summary>GET /api/users — List all users</summary>
    [HttpGet("users")]
    public IActionResult GetUsers() => Ok(_dataStore.GetAllUsers());

    /// <summary>GET /api/users/{id} — Get a user</summary>
    [HttpGet("users/{userId}")]
    public IActionResult GetUser(string userId)
    {
        var user = _dataStore.GetUser(userId);
        if (user == null) return NotFound(new { error = "User not found" });
        return Ok(user);
    }

    /// <summary>GET /api/users/{id}/history — Get user conversation history</summary>
    [HttpGet("users/{userId}/history")]
    public IActionResult GetUserHistory(string userId)
    {
        var user = _dataStore.GetUser(userId);
        if (user == null) return NotFound(new { error = "User not found" });
        var conversations = _dataStore.GetUserConversations(userId)
            .OrderByDescending(c => c.LastActivityAt)
            .Select(c => new
            {
                c.Id,
                c.Title,
                c.CurrentChannel,
                c.ActiveEmergencyId,
                c.CreatedAt,
                c.LastActivityAt,
                messageCount = c.Messages.Count,
                messages = c.Messages.OrderBy(m => m.Timestamp).Select(m => new
                {
                    m.Id,
                    m.Sender,
                    m.Content,
                    m.Channel,
                    m.Timestamp
                })
            });
        return Ok(new { user, conversations });
    }

    // === EMERGENCY ENDPOINTS ===

    /// <summary>POST /api/emergency — Log an emergency manually</summary>
    [HttpPost("emergency")]
    public IActionResult CreateEmergency([FromBody] CreateEmergencyRequest request)
    {
        var emergency = _dataStore.CreateEmergency(
            request.UserId, request.ConversationId ?? "", request.Type, request.Severity ?? "medium", request.Summary ?? "Manual emergency report");
        _logger.LogWarning("🚨 EMERGENCY LOGGED: {EmergencyId} - {Type}", emergency.Id, emergency.Type);
        return Ok(emergency);
    }

    /// <summary>GET /api/emergency — List all emergencies</summary>
    [HttpGet("emergency")]
    public IActionResult GetEmergencies() => Ok(_dataStore.GetAllEmergencies());

    /// <summary>GET /api/emergency/active — List active emergencies</summary>
    [HttpGet("emergency/active")]
    public IActionResult GetActiveEmergencies() => Ok(_dataStore.GetActiveEmergencies());

    /// <summary>GET /api/emergency/{id} — Get specific emergency</summary>
    [HttpGet("emergency/{emergencyId}")]
    public IActionResult GetEmergency(string emergencyId)
    {
        var emergency = _dataStore.GetEmergency(emergencyId);
        if (emergency == null) return NotFound(new { error = "Emergency not found" });
        return Ok(emergency);
    }

    /// <summary>PUT /api/emergency/{id}/status — Update emergency status</summary>
    [HttpPut("emergency/{emergencyId}/status")]
    public IActionResult UpdateEmergencyStatus(string emergencyId, [FromBody] UpdateStatusRequest request)
    {
        var emergency = _dataStore.GetEmergency(emergencyId);
        if (emergency == null) return NotFound(new { error = "Emergency not found" });
        _dataStore.UpdateEmergencyStatus(emergencyId, request.Status);
        _logger.LogInformation("Emergency {Id} status updated to {Status}", emergencyId, request.Status);
        return Ok(new { emergencyId, status = request.Status });
    }

    // === ALERT ENDPOINTS ===

    /// <summary>POST /api/alert — Send an alert (simulated)</summary>
    [HttpPost("alert")]
    public IActionResult SendAlert([FromBody] SendAlertRequest request)
    {
        var alert = _dataStore.CreateAlert(request.EmergencyId, request.Type ?? "sms", request.Recipient, request.Message);
        _logger.LogWarning("📢 ALERT SENT: {Type} to {Recipient} — {Message}", alert.Type, alert.Recipient, alert.Message);
        return Ok(new
        {
            alert.Id,
            alert.EmergencyId,
            alert.Type,
            alert.Recipient,
            alert.Message,
            alert.Status,
            alert.SentAt,
            simulated = true
        });
    }

    /// <summary>GET /api/alerts — List all alerts</summary>
    [HttpGet("alerts")]
    public IActionResult GetAlerts() => Ok(_dataStore.GetAlerts());

    // === DASHBOARD DATA ===

    /// <summary>GET /api/dashboard — Get overview stats</summary>
    [HttpGet("dashboard")]
    public IActionResult GetDashboard()
    {
        var emergencies = _dataStore.GetAllEmergencies().ToList();
        var alerts = _dataStore.GetAlerts().ToList();
        var users = _dataStore.GetAllUsers().ToList();
        var conversations = _dataStore.GetAllConversations().ToList();
        var allMessages = conversations.SelectMany(c => c.Messages).ToList();

        return Ok(new
        {
            totalUsers = users.Count,
            totalEmergencies = emergencies.Count,
            activeEmergencies = emergencies.Count(e => e.Status == "active"),
            respondingEmergencies = emergencies.Count(e => e.Status == "responding"),
            resolvedEmergencies = emergencies.Count(e => e.Status == "resolved"),
            totalAlerts = alerts.Count,
            totalConversations = conversations.Count,
            totalMessages = allMessages.Count,
            totalUserMessages = allMessages.Count(m => m.Sender == "user"),
            totalBotMessages = allMessages.Count(m => m.Sender == "bot"),
            channelBreakdown = allMessages.GroupBy(m => m.Channel).Select(g => new { channel = g.Key, count = g.Count() }),
            avgMessagesPerSession = conversations.Count > 0 ? Math.Round((double)allMessages.Count / conversations.Count, 1) : 0,
            recentEmergencies = emergencies.OrderByDescending(e => e.CreatedAt).Take(10),
            recentAlerts = alerts.OrderByDescending(a => a.SentAt).Take(10),
            emergencyByType = emergencies.GroupBy(e => e.Type).Select(g => new { type = g.Key, count = g.Count() }),
            // Flat message log: every request/response pair
            messageLog = allMessages.OrderByDescending(m => m.Timestamp).Select(m => new
            {
                m.Id,
                m.ConversationId,
                userId = conversations.FirstOrDefault(c => c.Id == m.ConversationId)?.UserId,
                userName = users.FirstOrDefault(u => u.Id == (conversations.FirstOrDefault(c => c.Id == m.ConversationId)?.UserId))?.Name,
                m.Sender,
                m.Content,
                m.Channel,
                m.Timestamp
            }),
            users = users.Select(u => new
            {
                u.Id,
                u.Name,
                u.Phone,
                u.CreatedAt,
                conversationCount = conversations.Count(c => c.UserId == u.Id),
                messageCount = conversations.Where(c => c.UserId == u.Id).Sum(c => c.Messages.Count),
                lastActive = conversations.Where(c => c.UserId == u.Id).OrderByDescending(c => c.LastActivityAt).FirstOrDefault()?.LastActivityAt
            }).OrderByDescending(u => u.lastActive),
            conversations = conversations.OrderByDescending(c => c.LastActivityAt).Select(c => new
            {
                c.Id,
                c.UserId,
                userName = users.FirstOrDefault(u => u.Id == c.UserId)?.Name,
                c.Title,
                c.CurrentChannel,
                messageCount = c.Messages.Count,
                c.CreatedAt,
                c.LastActivityAt
            })
        });
    }
}

public class CreateUserRequest
{
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? EmergencyContact { get; set; }
}

public class CreateEmergencyRequest
{
    public string UserId { get; set; } = string.Empty;
    public string? ConversationId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string? Severity { get; set; }
    public string? Summary { get; set; }
}

public class UpdateStatusRequest
{
    public string Status { get; set; } = string.Empty;
}

public class SendAlertRequest
{
    public string EmergencyId { get; set; } = string.Empty;
    public string? Type { get; set; }
    public string Recipient { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}
