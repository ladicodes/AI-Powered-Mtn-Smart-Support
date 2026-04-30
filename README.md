# Conversation Orchestrator

This is a .NET Web API project that demonstrates conversation orchestration across channels (voice, SMS, WhatsApp) using Azure Communication Services and Bot Framework.

## Architecture

- **ASP.NET Core Web API**: Hosts the bot and handles incoming messages.
- **Azure Bot Framework**: Manages conversation state and routing.
- **Azure Communication Services**: Provides SMS, WhatsApp, and voice capabilities.

## Features

- Receive messages from multiple channels via Bot Framework.
- Send responses via SMS, WhatsApp, or initiate voice calls.
- Basic continuity by allowing users to switch channels.

## Setup

1. Create an Azure Communication Services resource.
2. Get the connection string and update `appsettings.json`.
3. For WhatsApp, configure WhatsApp channel in ACS.
4. For voice, set up call automation.
5. Deploy the bot to Azure Bot Service and connect channels (SMS, WhatsApp, etc.).

## Running

```bash
dotnet run
```

The bot will be available at `/api/messages`.

## Usage

- Send a message to the bot.
- Say "switch to sms" to continue via SMS.
- Say "switch to whatsapp" to continue via WhatsApp.
- Say "call me" to initiate a voice call.

## Note

This is a basic implementation. For production, add proper error handling, authentication, and state management.
## Last Updated

This is the AI-Powered MTN Smart Support project - Enhanced version with conversation orchestration capabilities.
