namespace ConversationOrchestrator.Models;

public class User
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string? EmergencyContact { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Conversation
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string UserId { get; set; } = string.Empty;
    public string CurrentChannel { get; set; } = "web";
    public string? Title { get; set; }
    public List<Message> Messages { get; set; } = new();
    public string? ActiveEmergencyId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;
}

public class Message
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string ConversationId { get; set; } = string.Empty;
    public string Sender { get; set; } = string.Empty; // "user" or "bot"
    public string Content { get; set; } = string.Empty;
    public string Channel { get; set; } = "web";
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public class Emergency
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string UserId { get; set; } = string.Empty;
    public string ConversationId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty; // accident, fire, health, violence, etc.
    public string Severity { get; set; } = "unknown"; // critical, high, medium, low
    public string Status { get; set; } = "active"; // active, responding, resolved
    public string Summary { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public List<Alert> Alerts { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class Alert
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string EmergencyId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty; // sms, call, notification
    public string Recipient { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Status { get; set; } = "sent"; // sent, delivered, failed
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}

public class NearbyFacility
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty; // hospital, fire_station, police
    public string Address { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public double DistanceKm { get; set; }
    public string EstimatedTime { get; set; } = string.Empty;
}
