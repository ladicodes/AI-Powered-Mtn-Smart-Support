using Microsoft.Data.Sqlite;
using ConversationOrchestrator.Models;
using System.Security.Cryptography;
using System.Text;

namespace ConversationOrchestrator.Services;

public class DataStore
{
    private readonly string _connectionString;

    public DataStore(IConfiguration config)
    {
        var dbPath = Path.Combine(AppContext.BaseDirectory, "mtn_assistant.db");
        _connectionString = $"Data Source={dbPath}";
        InitializeDatabase();
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;";
        cmd.ExecuteNonQuery();
        return conn;
    }

    private void InitializeDatabase()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS Users (
                Id TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                Phone TEXT NOT NULL DEFAULT '',
                PasswordHash TEXT NOT NULL DEFAULT '',
                EmergencyContact TEXT,
                CreatedAt TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS Conversations (
                Id TEXT PRIMARY KEY,
                UserId TEXT NOT NULL,
                CurrentChannel TEXT NOT NULL DEFAULT 'web',
                Title TEXT,
                ActiveEmergencyId TEXT,
                CreatedAt TEXT NOT NULL,
                LastActivityAt TEXT NOT NULL,
                FOREIGN KEY (UserId) REFERENCES Users(Id)
            );
            CREATE TABLE IF NOT EXISTS Messages (
                Id TEXT PRIMARY KEY,
                ConversationId TEXT NOT NULL,
                Sender TEXT NOT NULL,
                Content TEXT NOT NULL,
                Channel TEXT NOT NULL DEFAULT 'web',
                Timestamp TEXT NOT NULL,
                FOREIGN KEY (ConversationId) REFERENCES Conversations(Id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_conv_user ON Conversations(UserId);
            CREATE INDEX IF NOT EXISTS idx_msg_conv ON Messages(ConversationId);
            CREATE INDEX IF NOT EXISTS idx_user_phone ON Users(Phone);
        ";
        cmd.ExecuteNonQuery();
    }

    // === PASSWORD HASHING ===
    public static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, 100_000, HashAlgorithmName.SHA256, 32);
        return Convert.ToBase64String(salt) + ":" + Convert.ToBase64String(hash);
    }

    public static bool VerifyPassword(string password, string storedHash)
    {
        var parts = storedHash.Split(':');
        if (parts.Length != 2) return false;
        var salt = Convert.FromBase64String(parts[0]);
        var expectedHash = Convert.FromBase64String(parts[1]);
        var actualHash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, 100_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }

    // === USERS ===
    public User CreateUser(string name, string phone, string? emergencyContact = null)
    {
        var user = new User { Name = name, Phone = phone, EmergencyContact = emergencyContact };
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO Users (Id, Name, Phone, PasswordHash, EmergencyContact, CreatedAt) VALUES (@id, @name, @phone, '', @ec, @created)";
        cmd.Parameters.AddWithValue("@id", user.Id);
        cmd.Parameters.AddWithValue("@name", user.Name);
        cmd.Parameters.AddWithValue("@phone", user.Phone);
        cmd.Parameters.AddWithValue("@ec", (object?)user.EmergencyContact ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@created", user.CreatedAt.ToString("o"));
        cmd.ExecuteNonQuery();
        return user;
    }

    public User RegisterUser(string name, string phone, string password)
    {
        var user = new User
        {
            Name = name,
            Phone = phone,
            PasswordHash = HashPassword(password)
        };
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO Users (Id, Name, Phone, PasswordHash, EmergencyContact, CreatedAt) VALUES (@id, @name, @phone, @hash, NULL, @created)";
        cmd.Parameters.AddWithValue("@id", user.Id);
        cmd.Parameters.AddWithValue("@name", user.Name);
        cmd.Parameters.AddWithValue("@phone", user.Phone);
        cmd.Parameters.AddWithValue("@hash", user.PasswordHash);
        cmd.Parameters.AddWithValue("@created", user.CreatedAt.ToString("o"));
        cmd.ExecuteNonQuery();
        return user;
    }

    public User? GetUserByPhone(string phone)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, Phone, PasswordHash, EmergencyContact, CreatedAt FROM Users WHERE Phone = @phone";
        cmd.Parameters.AddWithValue("@phone", phone);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public User? AuthenticateUser(string phone, string password)
    {
        var user = GetUserByPhone(phone);
        if (user == null || string.IsNullOrEmpty(user.PasswordHash)) return null;
        return VerifyPassword(password, user.PasswordHash) ? user : null;
    }

    public User? GetUser(string userId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, Phone, PasswordHash, EmergencyContact, CreatedAt FROM Users WHERE Id = @id";
        cmd.Parameters.AddWithValue("@id", userId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public User GetOrCreateUser(string userId)
    {
        var existing = GetUser(userId);
        if (existing != null) return existing;
        var user = new User { Id = userId, Name = "User-" + userId[..Math.Min(6, userId.Length)] };
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT OR IGNORE INTO Users (Id, Name, Phone, PasswordHash, EmergencyContact, CreatedAt) VALUES (@id, @name, '', '', NULL, @created)";
        cmd.Parameters.AddWithValue("@id", user.Id);
        cmd.Parameters.AddWithValue("@name", user.Name);
        cmd.Parameters.AddWithValue("@created", user.CreatedAt.ToString("o"));
        cmd.ExecuteNonQuery();
        return GetUser(userId) ?? user;
    }

    public IEnumerable<User> GetAllUsers()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, Phone, PasswordHash, EmergencyContact, CreatedAt FROM Users ORDER BY CreatedAt DESC";
        using var reader = cmd.ExecuteReader();
        var users = new List<User>();
        while (reader.Read()) users.Add(ReadUser(reader));
        return users;
    }

    private static User ReadUser(SqliteDataReader reader) => new()
    {
        Id = reader.GetString(0),
        Name = reader.GetString(1),
        Phone = reader.GetString(2),
        PasswordHash = reader.GetString(3),
        EmergencyContact = reader.IsDBNull(4) ? null : reader.GetString(4),
        CreatedAt = DateTime.Parse(reader.GetString(5))
    };

    // === CONVERSATIONS ===
    public Conversation GetOrCreateConversation(string conversationId, string userId)
    {
        var existing = GetConversation(conversationId);
        if (existing != null) return existing;

        var conv = new Conversation { Id = conversationId, UserId = userId };
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT OR IGNORE INTO Conversations (Id, UserId, CurrentChannel, Title, ActiveEmergencyId, CreatedAt, LastActivityAt) VALUES (@id, @uid, 'web', NULL, NULL, @created, @last)";
        cmd.Parameters.AddWithValue("@id", conv.Id);
        cmd.Parameters.AddWithValue("@uid", conv.UserId);
        cmd.Parameters.AddWithValue("@created", conv.CreatedAt.ToString("o"));
        cmd.Parameters.AddWithValue("@last", conv.LastActivityAt.ToString("o"));
        cmd.ExecuteNonQuery();
        return GetConversation(conversationId) ?? conv;
    }

    public Conversation? GetConversation(string conversationId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, UserId, CurrentChannel, Title, ActiveEmergencyId, CreatedAt, LastActivityAt FROM Conversations WHERE Id = @id";
        cmd.Parameters.AddWithValue("@id", conversationId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        var conv = ReadConversation(reader);
        conv.Messages = GetMessages(conversationId);
        return conv;
    }

    public IEnumerable<Conversation> GetUserConversations(string userId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, UserId, CurrentChannel, Title, ActiveEmergencyId, CreatedAt, LastActivityAt FROM Conversations WHERE UserId = @uid ORDER BY LastActivityAt DESC";
        cmd.Parameters.AddWithValue("@uid", userId);
        using var reader = cmd.ExecuteReader();
        var convs = new List<Conversation>();
        while (reader.Read())
        {
            var conv = ReadConversation(reader);
            conv.Messages = GetMessages(conv.Id);
            convs.Add(conv);
        }
        return convs;
    }

    public IEnumerable<Conversation> GetAllConversations()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, UserId, CurrentChannel, Title, ActiveEmergencyId, CreatedAt, LastActivityAt FROM Conversations ORDER BY LastActivityAt DESC";
        using var reader = cmd.ExecuteReader();
        var convs = new List<Conversation>();
        while (reader.Read())
        {
            var conv = ReadConversation(reader);
            conv.Messages = GetMessages(conv.Id);
            convs.Add(conv);
        }
        return convs;
    }

    public void UpdateConversation(string conversationId, string? title = null, string? channel = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        var sets = new List<string> { "LastActivityAt = @last" };
        cmd.Parameters.AddWithValue("@last", DateTime.UtcNow.ToString("o"));
        if (title != null) { sets.Add("Title = @title"); cmd.Parameters.AddWithValue("@title", title); }
        if (channel != null) { sets.Add("CurrentChannel = @channel"); cmd.Parameters.AddWithValue("@channel", channel); }
        cmd.CommandText = $"UPDATE Conversations SET {string.Join(", ", sets)} WHERE Id = @id";
        cmd.Parameters.AddWithValue("@id", conversationId);
        cmd.ExecuteNonQuery();
    }

    public bool DeleteConversation(string conversationId, string userId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Messages WHERE ConversationId = @cid AND @cid IN (SELECT Id FROM Conversations WHERE UserId = @uid); DELETE FROM Conversations WHERE Id = @cid AND UserId = @uid";
        cmd.Parameters.AddWithValue("@cid", conversationId);
        cmd.Parameters.AddWithValue("@uid", userId);
        return cmd.ExecuteNonQuery() > 0;
    }

    public int ClearAllUserHistory(string userId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            DELETE FROM Messages WHERE ConversationId IN (SELECT Id FROM Conversations WHERE UserId = @uid);
            DELETE FROM Conversations WHERE UserId = @uid;";
        cmd.Parameters.AddWithValue("@uid", userId);
        return cmd.ExecuteNonQuery();
    }

    public void AddMessage(string conversationId, string sender, string content, string channel)
    {
        var msg = new Message
        {
            ConversationId = conversationId,
            Sender = sender,
            Content = content,
            Channel = channel
        };
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO Messages (Id, ConversationId, Sender, Content, Channel, Timestamp) VALUES (@id, @cid, @sender, @content, @channel, @ts)";
        cmd.Parameters.AddWithValue("@id", msg.Id);
        cmd.Parameters.AddWithValue("@cid", msg.ConversationId);
        cmd.Parameters.AddWithValue("@sender", msg.Sender);
        cmd.Parameters.AddWithValue("@content", msg.Content);
        cmd.Parameters.AddWithValue("@channel", msg.Channel);
        cmd.Parameters.AddWithValue("@ts", msg.Timestamp.ToString("o"));
        cmd.ExecuteNonQuery();

        UpdateConversation(conversationId, channel: channel);
    }

    private List<Message> GetMessages(string conversationId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, ConversationId, Sender, Content, Channel, Timestamp FROM Messages WHERE ConversationId = @cid ORDER BY Timestamp ASC";
        cmd.Parameters.AddWithValue("@cid", conversationId);
        using var reader = cmd.ExecuteReader();
        var msgs = new List<Message>();
        while (reader.Read()) msgs.Add(new Message
        {
            Id = reader.GetString(0),
            ConversationId = reader.GetString(1),
            Sender = reader.GetString(2),
            Content = reader.GetString(3),
            Channel = reader.GetString(4),
            Timestamp = DateTime.Parse(reader.GetString(5))
        });
        return msgs;
    }

    private static Conversation ReadConversation(SqliteDataReader reader) => new()
    {
        Id = reader.GetString(0),
        UserId = reader.GetString(1),
        CurrentChannel = reader.GetString(2),
        Title = reader.IsDBNull(3) ? null : reader.GetString(3),
        ActiveEmergencyId = reader.IsDBNull(4) ? null : reader.GetString(4),
        CreatedAt = DateTime.Parse(reader.GetString(5)),
        LastActivityAt = DateTime.Parse(reader.GetString(6))
    };

    // === EMERGENCIES (kept in-memory — not core to telecom assistant) ===
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Emergency> _emergencies = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Alert> _alerts = new();

    public Emergency CreateEmergency(string userId, string conversationId, string type, string severity, string summary)
    {
        var emergency = new Emergency { UserId = userId, ConversationId = conversationId, Type = type, Severity = severity, Summary = summary };
        _emergencies[emergency.Id] = emergency;
        return emergency;
    }
    public Emergency? GetEmergency(string emergencyId) => _emergencies.GetValueOrDefault(emergencyId);
    public IEnumerable<Emergency> GetAllEmergencies() => _emergencies.Values;
    public IEnumerable<Emergency> GetActiveEmergencies() => _emergencies.Values.Where(e => e.Status == "active" || e.Status == "responding");
    public void UpdateEmergencyStatus(string emergencyId, string status)
    {
        if (_emergencies.TryGetValue(emergencyId, out var e)) { e.Status = status; e.UpdatedAt = DateTime.UtcNow; }
    }
    public Alert CreateAlert(string emergencyId, string type, string recipient, string message)
    {
        var alert = new Alert { EmergencyId = emergencyId, Type = type, Recipient = recipient, Message = message };
        _alerts[alert.Id] = alert;
        if (_emergencies.TryGetValue(emergencyId, out var e)) e.Alerts.Add(alert);
        return alert;
    }
    public IEnumerable<Alert> GetAlerts() => _alerts.Values;
}
