using ConversationOrchestrator.Services;
using Microsoft.AspNetCore.Mvc;

namespace ConversationOrchestrator.Controllers;

[ApiController]
public class AzureAIController : ControllerBase
{
    private readonly TranslatorService _translator;
    private readonly IConfiguration _config;

    public AzureAIController(TranslatorService translator, IConfiguration config)
    {
        _translator = translator;
        _config = config;
    }

    /// <summary>POST /api/translate — Translate text to target language</summary>
    [HttpPost("api/translate")]
    public async Task<IActionResult> Translate([FromBody] TranslateRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Text))
            return BadRequest(new { error = "Text is required" });
        if (string.IsNullOrWhiteSpace(req.To))
            return BadRequest(new { error = "Target language (to) is required" });

        var result = await _translator.TranslateAsync(req.Text, req.To, req.From);
        if (!result.Success)
            return StatusCode(500, new { error = result.Error });

        return Ok(new
        {
            translatedText = result.TranslatedText,
            detectedLanguage = result.DetectedLanguage,
            targetLanguage = result.TargetLanguage
        });
    }

    /// <summary>GET /api/languages — Get supported translation languages</summary>
    [HttpGet("api/languages")]
    public async Task<IActionResult> GetLanguages()
    {
        var languages = await _translator.GetSupportedLanguagesAsync();
        return Ok(languages);
    }

    /// <summary>POST /api/speech/recognize — Send WAV audio, get text back (server-side STT via Azure Speech REST API)</summary>
    [HttpPost("api/speech/recognize")]
    [RequestSizeLimit(10_000_000)] // 10MB max
    public async Task<IActionResult> RecognizeSpeech([FromForm] IFormFile audio, [FromForm] string? language)
    {
        var key = _config["AzureSpeech:Key"];
        var region = _config["AzureSpeech:Region"] ?? "eastus";

        if (string.IsNullOrEmpty(key))
            return StatusCode(500, new { error = "Azure Speech not configured" });

        if (audio == null || audio.Length == 0)
            return BadRequest(new { error = "No audio file provided" });

        var lang = string.IsNullOrEmpty(language) ? "en-US" : language;

        // Azure Speech REST API for short audio (up to 60 seconds)
        var url = $"https://{region}.stt.speech.microsoft.com/speech/recognition/conversation/cognitiveservices/v1?language={lang}&format=detailed";

        using var http = new HttpClient();
        http.DefaultRequestHeaders.Add("Ocp-Apim-Subscription-Key", key);
        http.DefaultRequestHeaders.Add("Accept", "application/json");

        using var audioMemStream = new MemoryStream();
        await audio.CopyToAsync(audioMemStream);
        var audioBytes = audioMemStream.ToArray();

        using var content = new ByteArrayContent(audioBytes);
        // WAV PCM 16-bit mono — the format our client sends
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");

        try
        {
            var response = await http.PostAsync(url, content);
            var body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                return StatusCode(500, new { error = $"Azure STT failed ({response.StatusCode})", details = body });

            // Parse the JSON response
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            var root = doc.RootElement;
            var status = root.GetProperty("RecognitionStatus").GetString();

            if (status == "Success")
            {
                var displayText = root.GetProperty("DisplayText").GetString();
                return Ok(new { text = displayText, status = "success" });
            }
            else if (status == "NoMatch" || status == "InitialSilenceTimeout")
            {
                return Ok(new { text = "", status = "no_speech", message = "No speech detected in audio" });
            }
            else
            {
                return Ok(new { text = "", status = status?.ToLower(), message = $"Recognition status: {status}" });
            }
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = $"STT exception: {ex.Message}" });
        }
    }

    /// <summary>GET /api/speech/token — Get Azure Speech SDK auth token for browser use</summary>
    [HttpGet("api/speech/token")]
    public async Task<IActionResult> GetSpeechToken()
    {
        var key = _config["AzureSpeech:Key"];
        var region = _config["AzureSpeech:Region"] ?? "eastus";
        var endpoint = _config["AzureSpeech:Endpoint"];

        if (string.IsNullOrEmpty(key))
            return StatusCode(500, new { error = "Azure Speech not configured" });

        // Try to get auth token from the resource endpoint or regional endpoint
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Add("Ocp-Apim-Subscription-Key", key);

        string tokenUrl;
        if (!string.IsNullOrEmpty(endpoint))
            tokenUrl = $"{endpoint.TrimEnd('/')}/sts/v1.0/issueToken";
        else
            tokenUrl = $"https://{region}.api.cognitive.microsoft.com/sts/v1.0/issueToken";

        try
        {
            var response = await http.PostAsync(tokenUrl, new StringContent(""));
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync();
                return StatusCode(500, new { error = $"Token request failed ({response.StatusCode})", details = errorBody, tokenUrl });
            }

            var token = await response.Content.ReadAsStringAsync();
            return Ok(new { token, region, key, endpoint });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = $"Token request exception: {ex.Message}", tokenUrl });
        }
    }
}

public class TranslateRequest
{
    public string Text { get; set; } = "";
    public string To { get; set; } = "";
    public string? From { get; set; }
}
