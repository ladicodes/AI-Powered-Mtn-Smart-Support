using Azure.Communication.Sms;
using ConversationOrchestrator.Models;

namespace ConversationOrchestrator.Services;

/// <summary>
/// Handles real SMS and WhatsApp delivery via Azure Communication Services.
/// SMS: Uses Azure.Communication.Sms to send real text messages.
/// WhatsApp: Uses Azure.Communication.Messages (requires WhatsApp Business registration).
/// </summary>
public class ChannelService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<ChannelService> _logger;
    private SmsClient? _smsClient;

    public ChannelService(IConfiguration configuration, ILogger<ChannelService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    private SmsClient GetSmsClient()
    {
        if (_smsClient != null) return _smsClient;

        var connectionString = _configuration["AzureCommunicationServices:ConnectionString"];
        if (string.IsNullOrEmpty(connectionString))
            throw new InvalidOperationException("AzureCommunicationServices:ConnectionString is not configured.");

        _smsClient = new SmsClient(connectionString);
        return _smsClient;
    }

    /// <summary>
    /// Send a real SMS via Azure Communication Services.
    /// </summary>
    /// <param name="fromNumber">ACS phone number (e.g. +1234567890)</param>
    /// <param name="toNumber">Recipient phone (e.g. +2348012345678)</param>
    /// <param name="message">Text message body (max ~1600 chars, auto-splits)</param>
    /// <returns>Result with messageId and status</returns>
    public async Task<SmsDeliveryResult> SendSmsAsync(string toNumber, string message)
    {
        var fromNumber = _configuration["AzureCommunicationServices:PhoneNumber"];
        if (string.IsNullOrEmpty(fromNumber))
            throw new InvalidOperationException("AzureCommunicationServices:PhoneNumber is not configured. Get one from Azure Portal > Communication Services > Phone Numbers.");

        // Truncate if too long for SMS (keep it readable)
        if (message.Length > 1500)
            message = message[..1497] + "...";

        // Clean markdown formatting for SMS
        message = CleanForSms(message);

        try
        {
            var client = GetSmsClient();
            var response = await client.SendAsync(fromNumber, toNumber, message);

            _logger.LogInformation("SMS sent to {To} | MessageId: {Id} | Status: {Status}",
                toNumber, response.Value.MessageId, response.Value.Successful);

            return new SmsDeliveryResult
            {
                Success = response.Value.Successful,
                MessageId = response.Value.MessageId,
                To = toNumber,
                ErrorMessage = response.Value.Successful ? null : response.Value.ErrorMessage
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send SMS to {To}", toNumber);
            return new SmsDeliveryResult
            {
                Success = false,
                To = toNumber,
                ErrorMessage = ex.Message
            };
        }
    }

    /// <summary>
    /// Send SMS to multiple recipients at once.
    /// </summary>
    public async Task<List<SmsDeliveryResult>> SendSmsBulkAsync(IEnumerable<string> toNumbers, string message)
    {
        var results = new List<SmsDeliveryResult>();
        foreach (var number in toNumbers)
        {
            var result = await SendSmsAsync(number, message);
            results.Add(result);
        }
        return results;
    }

    /// <summary>
    /// Clean markdown/HTML for plain SMS text.
    /// </summary>
    private static string CleanForSms(string text)
    {
        return text
            .Replace("**", "")
            .Replace("*", "")
            .Replace("##", "")
            .Replace("#", "")
            .Replace("`", "")
            .Replace("---", "—")
            .Replace("  ", " ")
            .Trim();
    }
}

public class SmsDeliveryResult
{
    public bool Success { get; set; }
    public string? MessageId { get; set; }
    public string To { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
}
