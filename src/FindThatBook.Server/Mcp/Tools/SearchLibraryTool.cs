using System.ComponentModel;
using FindThatBook.Core.Interfaces;
using FindThatBook.Core.Models;
using ModelContextProtocol.Server;

namespace FindThatBook.Server.Mcp.Tools;

[McpServerToolType]
public class SearchLibraryTool
{
    private readonly IAiService _aiService;
    private readonly ILibraryService _libraryService;

    public SearchLibraryTool(IAiService aiService, ILibraryService libraryService)
    {
        _aiService = aiService;
        _libraryService = libraryService;
    }

    [McpServerTool(Name = "search_library"), Description("Search for books using a messy query. Uses AI to normalize the query and explain why results match.")]
    public async Task<IEnumerable<BookResult>> SearchLibrary(
        [Description("The raw, messy search string from the user.")] string messyQuery)
    {
        // Phase 1: AI Normalization
        Console.WriteLine("[SearchLibraryTool] Analyzing query with AI...");
        var parameters = await _aiService.ExtractSearchParametersAsync(messyQuery);

        // Phase 2: Open Library Search
        Console.WriteLine($"[SearchLibraryTool] Searching library for '{parameters.Title ?? messyQuery}'...");
        var books = (await _libraryService.SearchBooksAsync(parameters)).ToList();

        if (!books.Any())
        {
            Console.WriteLine("[SearchLibraryTool] No matches found.");
            return books;
        }

        // Phase 3: AI Re-Ranking — correct semantic mismatches from field-based ranking
        Console.WriteLine("[SearchLibraryTool] Re-ranking results with AI...");
        books = await _aiService.ReRankBooksAsync(messyQuery, books);

        // Phase 4: AI Explanation — Parallelized to avoid timeouts
        Console.WriteLine($"[SearchLibraryTool] Found {books.Count} matches. Generating AI explanations...");
        var tasks = books.Select(async book =>
        {
            try
            {
                book.Explanation = await _aiService.GenerateExplanationAsync(messyQuery, book);
            }
            catch
            {
                book.Explanation = "Unable to generate AI explanation at this time.";
            }
            return book;
        });

        var results = await Task.WhenAll(tasks);
        Console.WriteLine("[SearchLibraryTool] Done.");
        return results;
    }
}
