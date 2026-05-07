using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FindThatBook.Core.Interfaces;
using FindThatBook.Core.Models;
using Microsoft.Extensions.Configuration;

namespace FindThatBook.Infrastructure.Services;

public class GeminiService : IGeminiService
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;

    public GeminiService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _apiKey = configuration["Gemini:ApiKey"] ?? throw new ArgumentNullException("Gemini:ApiKey");
    }

    public async Task<SearchParameters> ExtractSearchParametersAsync(string messyQuery)
    {
        var prompt = $@"Analyze this messy book search query and extract title, author, and keywords.
Return ONLY a JSON object: {{ ""title"": string|null, ""author"": string|null, ""keywords"": [string] }}
Query: {messyQuery}";

        var response = await CallGeminiAsync(prompt);
        try 
        {
            // Simple extraction logic - in production use a robust JSON parser for LLM output
            var jsonStart = response.IndexOf("{");
            var jsonEnd = response.LastIndexOf("}") + 1;
            var json = response.Substring(jsonStart, jsonEnd - jsonStart);
            return JsonSerializer.Deserialize<SearchParameters>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) 
                   ?? new SearchParameters();
        }
        catch
        {
            return new SearchParameters { Keywords = new[] { messyQuery } };
        }
    }

    public async Task<string> GenerateExplanationAsync(string messyQuery, BookResult matchedBook)
    {
        var prompt = $@"Explain in 1-2 sentences why this book matches the user's query.
The author field might indicate if they are a Primary Author or a Contributor. Your explanation should explicitly highlight this distinction (e.g. 'Exact title match; Tolkien is primary author; Dixon listed as contributor.').
Query: {messyQuery}
Matched Book: {matchedBook.Title} by {matchedBook.Author} ({matchedBook.FirstPublishYear})
Explanation:";

        return await CallGeminiAsync(prompt);
    }

    private async Task<string> CallGeminiAsync(string prompt)
    {
        Console.WriteLine("[Gemini] Sending request to v1beta API...");
        var url = "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent";
        
        var body = new
        {
            contents = new[]
            {
                new { parts = new[] { new { text = prompt } } }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("x-goog-api-key", _apiKey);
        request.Content = JsonContent.Create(body);

        var response = await _httpClient.SendAsync(request);
        
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync();
            Console.WriteLine($"[Gemini] Error: {response.StatusCode} - {error}");
            throw new Exception($"Gemini API error ({response.StatusCode}): {error}");
        }

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Console.WriteLine("[Gemini] Response received");
        
        return result.GetProperty("candidates")[0]
                     .GetProperty("content")
                     .GetProperty("parts")[0]
                     .GetProperty("text").GetString() ?? "";
    }
}
