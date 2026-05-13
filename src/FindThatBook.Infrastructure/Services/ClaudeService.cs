using System.Net.Http.Json;
using System.Text.Json;
using FindThatBook.Core.Interfaces;
using FindThatBook.Core.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace FindThatBook.Infrastructure.Services;

public class ClaudeService : IClaudeService
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private const string ApiUrl = "https://api.anthropic.com/v1/messages";
    private const string ApiVersion = "2023-06-01";
    private const string Model = "claude-haiku-4-5-20251001";

    public ClaudeService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _apiKey = configuration["Anthropic:ApiKey"]
            ?? throw new InvalidOperationException("Anthropic:ApiKey not configured — cannot use Claude fallback.");
    }

    public async Task<string> CallAsync(string prompt, float temperature, int topK)
    {
        Console.WriteLine($"[Claude] Sending request (temp={temperature}, topK={topK})...");

        var body = new
        {
            model = Model,
            max_tokens = 1024,
            temperature,
            top_k = topK,
            messages = new[]
            {
                new { role = "user", content = prompt }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl);
        request.Headers.Add("x-api-key", _apiKey);
        request.Headers.Add("anthropic-version", ApiVersion);
        request.Content = JsonContent.Create(body);

        var response = await _httpClient.SendAsync(request);

        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync();
            Console.WriteLine($"[Claude] Error: {response.StatusCode} - {error}");
            throw new Exception($"Claude API error ({response.StatusCode}): {error}");
        }

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Console.WriteLine("[Claude] Response received");

        // Claude response format: { content: [{ type: "text", text: "..." }] }
        return result.GetProperty("content")[0]
                     .GetProperty("text").GetString() ?? "";
    }
}
