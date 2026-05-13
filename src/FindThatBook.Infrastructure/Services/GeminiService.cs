using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FindThatBook.Core.Interfaces;
using FindThatBook.Core.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace FindThatBook.Infrastructure.Services;

public class GeminiService : IAiService
{
    private readonly HttpClient _httpClient;
    private readonly IClaudeService _claudeService;
    private readonly LlmSettings _llmSettings;
    private readonly string _apiKey;

    public GeminiService(HttpClient httpClient, IConfiguration configuration, IClaudeService claudeService, IOptions<LlmSettings> llmSettings)
    {
        _httpClient = httpClient;
        _claudeService = claudeService;
        _llmSettings = llmSettings.Value;
        _apiKey = configuration["Gemini:ApiKey"] ?? throw new ArgumentNullException("Gemini:ApiKey");
    }

    public async Task<SearchParameters> ExtractSearchParametersAsync(string messyQuery)
    {
        var prompt = PromptTemplates.ExtractParameters(messyQuery);

        var response = await CallGeminiAsync(prompt,
            _llmSettings.ExtractionTemperature, _llmSettings.ExtractionTopP, _llmSettings.ExtractionTopK);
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

    public async Task<List<BookResult>> ReRankBooksAsync(string messyQuery, List<BookResult> candidates)
    {
        if (candidates.Count <= 1) return candidates;

        var candidateList = new StringBuilder();
        for (int i = 0; i < candidates.Count; i++)
        {
            var b = candidates[i];
            candidateList.AppendLine($"[{i}] \"{b.Title}\" by {b.Author} ({b.FirstPublishYear ?? "unknown year"})");
        }

        var prompt = PromptTemplates.Rerank(messyQuery, candidateList.ToString());

        var response = await CallGeminiAsync(prompt,
            _llmSettings.RerankTemperature, _llmSettings.RerankTopP, _llmSettings.RerankTopK);
        try
        {
            var jsonStart = response.IndexOf("[");
            var jsonEnd = response.LastIndexOf("]") + 1;
            var json = response.Substring(jsonStart, jsonEnd - jsonStart);
            var indices = JsonSerializer.Deserialize<int[]>(json);

            if (indices == null || indices.Length == 0)
            {
                Console.WriteLine("[Gemini] Re-rank returned empty indices, keeping original order.");
                return candidates;
            }

            // Build re-ordered list, append any missing indices at the end
            var reranked = new List<BookResult>();
            var used = new HashSet<int>();

            foreach (var idx in indices)
            {
                if (idx >= 0 && idx < candidates.Count && used.Add(idx))
                {
                    reranked.Add(candidates[idx]);
                }
            }

            // Append any candidates the LLM omitted (defensive)
            for (int i = 0; i < candidates.Count; i++)
            {
                if (used.Add(i))
                {
                    reranked.Add(candidates[i]);
                }
            }

            Console.WriteLine($"[Gemini] Re-ranked order: [{string.Join(", ", indices)}]");
            return reranked;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Gemini] Re-rank parse failed ({ex.Message}), keeping original order.");
            return candidates;
        }
    }

    public async Task<string> GenerateExplanationAsync(string messyQuery, BookResult matchedBook)
    {
        var prompt = PromptTemplates.GenerateExplanation(
            messyQuery, matchedBook.Title, matchedBook.Author, matchedBook.FirstPublishYear);

        return await CallGeminiAsync(prompt,
            _llmSettings.ExplanationTemperature, _llmSettings.ExplanationTopP, _llmSettings.ExplanationTopK);
    }

    private async Task<string> CallGeminiAsync(string prompt, float temperature, float topP, int topK)
    {
        Console.WriteLine($"[Gemini] Sending request (temp={temperature}, topP={topP}, topK={topK})...");
        var url = "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent";
        
        var body = new
        {
            contents = new[]
            {
                new { parts = new[] { new { text = prompt } } }
            },
            generationConfig = new
            {
                temperature,
                topP,
                topK
            }
        };

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Add("x-goog-api-key", _apiKey);
            request.Content = JsonContent.Create(body);

            var response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                var statusCode = (int)response.StatusCode;

                // Fallback to Claude on 429 (rate limit) or quota errors
                if (statusCode == 429 || error.Contains("quota", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"[Gemini] Rate limited ({response.StatusCode}), falling back to Claude...");
                    return await _claudeService.CallAsync(prompt, temperature, topK);
                }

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
        catch (HttpRequestException ex)
        {
            // Network-level failures also fall back to Claude
            Console.WriteLine($"[Gemini] Network error ({ex.Message}), falling back to Claude...");
            return await _claudeService.CallAsync(prompt, temperature, topK);
        }
    }
}
