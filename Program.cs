using ConversationOrchestrator.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services
builder.Services.AddControllers();

// Core services
builder.Services.AddSingleton<DataStore>();
builder.Services.AddSingleton<VitalLinkAIEngine>();
builder.Services.AddSingleton<ChannelService>();
builder.Services.AddSingleton<TranslatorService>();

var app = builder.Build();

// Serve static files (chat UI, admin dashboard)
app.UseStaticFiles();
app.MapControllers();

// Root → VitalLink chat UI
app.MapGet("/", () => Results.Redirect("/index.html"));

app.MapGet("/health", () => new { status = "healthy", service = "VitalLink", timestamp = DateTime.UtcNow });

app.Run();
