using Microsoft.AspNetCore.Mvc;
using ConversationOrchestrator.Services;

namespace ConversationOrchestrator.Controllers;

[Route("api/auth")]
[ApiController]
public class AuthController : ControllerBase
{
    private readonly DataStore _dataStore;
    private readonly ILogger<AuthController> _logger;

    public AuthController(DataStore dataStore, ILogger<AuthController> logger)
    {
        _dataStore = dataStore;
        _logger = logger;
    }

    /// <summary>POST /api/auth/register — Register new customer</summary>
    [HttpPost("register")]
    public IActionResult Register([FromBody] RegisterRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Phone) || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { error = "Name, phone, and password are required" });

        if (request.Password.Length < 4)
            return BadRequest(new { error = "Password must be at least 4 characters" });

        // Check if phone already registered
        var existing = _dataStore.GetUserByPhone(request.Phone);
        if (existing != null)
            return Conflict(new { error = "Phone number already registered. Please login instead." });

        var user = _dataStore.RegisterUser(request.Name.Trim(), request.Phone.Trim(), request.Password);
        _logger.LogInformation("New user registered: {UserId} - {Name} - {Phone}", user.Id, user.Name, user.Phone);

        return Ok(new
        {
            user.Id,
            user.Name,
            user.Phone,
            user.CreatedAt,
            message = "Registration successful! Welcome to MTN AI Assistant."
        });
    }

    /// <summary>POST /api/auth/login — Login existing customer</summary>
    [HttpPost("login")]
    public IActionResult Login([FromBody] LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Phone) || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { error = "Phone and password are required" });

        var user = _dataStore.AuthenticateUser(request.Phone.Trim(), request.Password);
        if (user == null)
            return Unauthorized(new { error = "Invalid phone number or password" });

        _logger.LogInformation("User logged in: {UserId} - {Name}", user.Id, user.Name);

        return Ok(new
        {
            user.Id,
            user.Name,
            user.Phone,
            user.CreatedAt,
            message = "Login successful! Welcome back."
        });
    }

    /// <summary>DELETE /api/auth/sessions/{conversationId} — Delete a specific session</summary>
    [HttpDelete("sessions/{conversationId}")]
    public IActionResult DeleteSession(string conversationId, [FromQuery] string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return BadRequest(new { error = "userId is required" });

        var deleted = _dataStore.DeleteConversation(conversationId, userId);
        if (!deleted)
            return NotFound(new { error = "Session not found or doesn't belong to you" });

        _logger.LogInformation("Session {SessionId} deleted by user {UserId}", conversationId, userId);
        return Ok(new { message = "Session deleted successfully" });
    }

    /// <summary>DELETE /api/auth/history — Clear all chat history for a user</summary>
    [HttpDelete("history")]
    public IActionResult ClearHistory([FromQuery] string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return BadRequest(new { error = "userId is required" });

        var count = _dataStore.ClearAllUserHistory(userId);
        _logger.LogInformation("All history cleared for user {UserId}, {Count} records removed", userId, count);
        return Ok(new { message = "All chat history cleared", recordsRemoved = count });
    }
}

public class RegisterRequest
{
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public class LoginRequest
{
    public string Phone { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}
