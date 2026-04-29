using Microsoft.Bot.Builder;
using Microsoft.Bot.Schema;
using Azure.Communication.Sms;
using Azure.Communication.Messages;
using Azure.Communication.CallAutomation;
using Azure.Communication;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ConversationOrchestrator.Bots;

public class ConversationOrchestratorBot : ActivityHandler
{
    private readonly SmsClient _smsClient;
    private readonly NotificationMessagesClient _messagesClient;
    private readonly CallAutomationClient _callClient;

    public ConversationOrchestratorBot(SmsClient smsClient, NotificationMessagesClient messagesClient, CallAutomationClient callClient)
    {
        _smsClient = smsClient;
        _messagesClient = messagesClient;
        _callClient = callClient;
    }

    protected override async Task OnMessageActivityAsync(ITurnContext<IMessageActivity> turnContext, CancellationToken cancellationToken)
    {
        var text = turnContext.Activity.Text?.ToLowerInvariant();

        // Simple orchestration logic: if message contains "switch to sms", send SMS
        // For continuity, we can store user preferences in conversation state

        if (text != null && text.Contains("switch to sms"))
        {
            // Send SMS to continue conversation
            await SendSmsAsync("+1234567890", "Continuing conversation via SMS: " + turnContext.Activity.Text);
            await turnContext.SendActivityAsync(MessageFactory.Text("Switched to SMS. Check your phone."), cancellationToken);
        }
        else if (text != null && text.Contains("switch to whatsapp"))
        {
            // Send WhatsApp message - simplified
            // await SendWhatsAppAsync("+1234567890", "Continuing conversation via WhatsApp: " + turnContext.Activity.Text);
            await turnContext.SendActivityAsync(MessageFactory.Text("WhatsApp switch not implemented yet."), cancellationToken);
        }
        else if (text != null && text.Contains("call me"))
        {
            // Initiate voice call - placeholder
            await turnContext.SendActivityAsync(MessageFactory.Text("Voice call not implemented yet."), cancellationToken);
        }
        else
        {
            // Echo back
            await turnContext.SendActivityAsync(MessageFactory.Text($"You said: {turnContext.Activity.Text}"), cancellationToken);
        }
    }

    private async Task SendSmsAsync(string toPhoneNumber, string message)
    {
        var smsSendResult = await _smsClient.SendAsync(
            from: "+1234567890", // Your ACS phone number
            to: toPhoneNumber,
            message: message);
    }

    private async Task SendWhatsAppAsync(string toPhoneNumber, string message)
    {
        // Placeholder for WhatsApp send
        // Use appropriate API
    }
}