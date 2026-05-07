using System.Text.Json;
using FindThatBook.Core.Interfaces;
using FindThatBook.Core.Models;

namespace FindThatBook.Server.Mcp.Tools;

public class SearchLibraryTool : IMcpTool
{
    private readonly IGeminiService _geminiService;
    private readonly ILibraryService _libraryService;

    public SearchLibraryTool(IGeminiService geminiService, ILibraryService libraryService)
    {
        _geminiService = geminiService;
        _libraryService = libraryService;
    }

    public string Name => "search_library";
    public string Description => "Search for books using a messy query. Uses AI to normalize the query and explain why results match.";

    public object ParametersSchema => new
    {
        type = "object",
        properties = new
        {
            messyQuery = new
            {
                type = "string",
                description = "The raw, messy search string from the user."
            }
        },
        required = new[] { "messyQuery" }
    };

    public async Task<object> ExecuteAsync(IDictionary<string, object> arguments, Func<string, Task> onProgress)
    {
        // Check for both camelCase and snake_case to be robust
        string? messyQuery = null;
        
        foreach (var key in new[] { "messyQuery", "messy_query" })
        {
            if (arguments.TryGetValue(key, out var val))
            {
                if (val is string s) messyQuery = s;
                else if (val is JsonElement je && je.ValueKind == JsonValueKind.String) messyQuery = je.GetString();
                
                if (messyQuery != null) break;
            }
        }

        if (string.IsNullOrEmpty(messyQuery))
        {
            throw new ArgumentException("messyQuery is required and must be a string.");
        }

        // Phase 1: AI Normalization
        await onProgress("Analyzing your query with AI...");
        var parameters = await _geminiService.ExtractSearchParametersAsync(messyQuery);

        // Phase 2: Open Library Search
        await onProgress($"Searching the library for '{parameters.Title ?? messyQuery}'...");
        var books = (await _libraryService.SearchBooksAsync(parameters)).ToList();

        if (!books.Any())
        {
            await onProgress("No matches found in the library.");
            return books;
        }

        // Phase 3: AI Explanation - Parallelized to avoid timeouts
        await onProgress($"Found {books.Count} matches. Generating AI explanations...");
        var tasks = books.Select(async book =>
        {
            try 
            {
                book.Explanation = await _geminiService.GenerateExplanationAsync(messyQuery, book);
            }
            catch 
            {
                book.Explanation = "Unable to generate AI explanation at this time.";
            }
            return book;
        });

        return await Task.WhenAll(tasks);
    }
}
