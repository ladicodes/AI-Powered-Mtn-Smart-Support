using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ConversationOrchestrator.Services;

public class TranslatorService
{
    private readonly string _key;
    private readonly string _endpoint;
    private readonly string _region;
    private readonly HttpClient _http;

    public TranslatorService(IConfiguration config)
    {
        _key = config["AzureTranslator:Key"] ?? "";
        _endpoint = config["AzureTranslator:Endpoint"]?.TrimEnd('/') ?? "https://api.cognitive.microsofttranslator.com";
        _region = config["AzureTranslator:Region"] ?? "eastus";
        _http = new HttpClient();
    }

    public async Task<TranslateResult> TranslateAsync(string text, string targetLang, string? sourceLang = null)
    {
        var route = $"/translate?api-version=3.0&to={Uri.EscapeDataString(targetLang)}";
        if (!string.IsNullOrEmpty(sourceLang))
            route += $"&from={Uri.EscapeDataString(sourceLang)}";

        var body = JsonSerializer.Serialize(new[] { new { Text = text } });
        using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint + route);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("Ocp-Apim-Subscription-Key", _key);
        request.Headers.Add("Ocp-Apim-Subscription-Region", _region);

        var response = await _http.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            return new TranslateResult { Success = false, Error = $"Translation failed: {response.StatusCode}" };

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var first = root[0];
        var translation = first.GetProperty("translations")[0];
        var translatedText = translation.GetProperty("text").GetString() ?? "";
        var detectedLang = first.TryGetProperty("detectedLanguage", out var dl)
            ? dl.GetProperty("language").GetString() ?? "unknown"
            : sourceLang ?? "unknown";

        return new TranslateResult
        {
            Success = true,
            TranslatedText = translatedText,
            DetectedLanguage = detectedLang,
            TargetLanguage = targetLang
        };
    }

    public async Task<List<SupportedLanguage>> GetSupportedLanguagesAsync()
    {
        var response = await _http.GetAsync("https://api.cognitive.microsofttranslator.com/languages?api-version=3.0&scope=translation");
        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var translation = doc.RootElement.GetProperty("translation");

        var languages = new List<SupportedLanguage>();
        foreach (var prop in translation.EnumerateObject())
        {
            languages.Add(new SupportedLanguage
            {
                Code = prop.Name,
                Name = prop.Value.GetProperty("name").GetString() ?? prop.Name,
                NativeName = prop.Value.GetProperty("nativeName").GetString() ?? prop.Name
            });
        }
        return languages.OrderBy(l => l.Name).ToList();
    }
}

public class TranslateResult
{
    public bool Success { get; set; }
    public string TranslatedText { get; set; } = "";
    public string DetectedLanguage { get; set; } = "";
    public string TargetLanguage { get; set; } = "";
    public string? Error { get; set; }
}

public class SupportedLanguage
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string NativeName { get; set; } = "";
}
