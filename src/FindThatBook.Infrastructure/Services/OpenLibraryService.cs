using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FindThatBook.Core.Interfaces;
using FindThatBook.Core.Models;

namespace FindThatBook.Infrastructure.Services;

public class OpenLibraryService : ILibraryService
{
    private readonly HttpClient _httpClient;
    
    // In-memory cache for authors to avoid hammering the API
    private readonly ConcurrentDictionary<string, string> _authorCache = new();

    public OpenLibraryService(HttpClient httpClient)
    {
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri("https://openlibrary.org/");
    }

    public async Task<IEnumerable<BookResult>> SearchBooksAsync(SearchParameters parameters)
    {
        var titleSearch = parameters.Title != null ? Uri.EscapeDataString(parameters.Title) : "";
        var authorSearch = parameters.Author != null ? Uri.EscapeDataString(parameters.Author) : "";
        var qSearch = parameters.Keywords.Any() ? Uri.EscapeDataString(string.Join(" ", parameters.Keywords)) : "";

        var queryParts = new List<string>();
        if (!string.IsNullOrEmpty(titleSearch)) queryParts.Add($"title={titleSearch}");
        if (!string.IsNullOrEmpty(authorSearch)) queryParts.Add($"author={authorSearch}");
        if (!string.IsNullOrEmpty(qSearch)) queryParts.Add($"q={qSearch}");

        if (!queryParts.Any() && !string.IsNullOrEmpty(parameters.Title)) 
        {
            queryParts.Add($"q={titleSearch}");
        }

        var query = string.Join("&", queryParts);
        Console.WriteLine($"[OpenLibrary] Searching: {query}");
        
        HttpResponseMessage response;
        try
        {
            response = await _httpClient.GetAsync($"/search.json?{query}&limit=15");
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"[OpenLibrary] Network error: {ex.Message}");
            return Enumerable.Empty<BookResult>();
        }

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"[OpenLibrary] Error: {response.StatusCode}");
            return Enumerable.Empty<BookResult>();
        }

        var content = await response.Content.ReadFromJsonAsync<JsonElement>();
        if (!content.TryGetProperty("docs", out var docs))
        {
            return Enumerable.Empty<BookResult>();
        }

        var searchResults = docs.EnumerateArray().ToList();
        Console.WriteLine($"[OpenLibrary] Fetched top {searchResults.Count} results for deep processing.");

        var candidates = new ConcurrentBag<CandidateBook>();

        // Parallel fetch for deep details
        var tasks = searchResults.Select(async doc =>
        {
            try
            {
                var workKey = doc.TryGetProperty("key", out var k) ? k.GetString() : null;
                if (string.IsNullOrEmpty(workKey)) return;

                var firstPublishYear = doc.TryGetProperty("first_publish_year", out var y) ? y.GetInt32().ToString() : null;
                var coverId = doc.TryGetProperty("cover_i", out var c) ? c.GetInt32().ToString() : null;
                var title = doc.TryGetProperty("title", out var t) ? t.GetString() : "Unknown";

                var authorNamesFromSearch = new List<string>();
                if (doc.TryGetProperty("author_name", out var an))
                {
                    foreach (var name in an.EnumerateArray()) authorNamesFromSearch.Add(name.GetString() ?? "");
                }

                var authorKeysFromSearch = new List<string>();
                if (doc.TryGetProperty("author_key", out var ak))
                {
                    foreach (var key in ak.EnumerateArray()) authorKeysFromSearch.Add($"/authors/{key.GetString()}");
                }

                // Deep fetch canonical work
                var workResponse = await _httpClient.GetAsync($"{workKey}.json");
                if (!workResponse.IsSuccessStatusCode) return;
                var workContent = await workResponse.Content.ReadFromJsonAsync<JsonElement>();

                var primaryAuthorKeys = new HashSet<string>();
                if (workContent.TryGetProperty("authors", out var authorsArray))
                {
                    foreach (var authorEntry in authorsArray.EnumerateArray())
                    {
                        if (authorEntry.TryGetProperty("author", out var authorObj) && authorObj.TryGetProperty("key", out var aKey))
                        {
                            var akeyString = aKey.GetString();
                            if (!string.IsNullOrEmpty(akeyString))
                            {
                                primaryAuthorKeys.Add(akeyString);
                            }
                        }
                    }
                }

                var primaryAuthors = new List<string>();
                var contributors = new List<string>();

                // Fetch actual author names
                var allKeysToFetch = primaryAuthorKeys.Union(authorKeysFromSearch).Distinct();
                var authorMap = new Dictionary<string, string>();

                foreach (var fetchKey in allKeysToFetch)
                {
                    if (string.IsNullOrEmpty(fetchKey)) continue;
                    var name = await GetAuthorNameAsync(fetchKey);
                    if (!string.IsNullOrEmpty(name))
                    {
                        authorMap[fetchKey] = name;
                    }
                }

                // Categorize
                foreach (var pk in primaryAuthorKeys)
                {
                    if (authorMap.TryGetValue(pk, out var name))
                    {
                        primaryAuthors.Add(name);
                    }
                }

                foreach (var searchKey in authorKeysFromSearch)
                {
                    if (!primaryAuthorKeys.Contains(searchKey) && authorMap.TryGetValue(searchKey, out var name))
                    {
                        contributors.Add(name);
                    }
                }

                // If deep fetch failed to find authors, fallback to search.json authors as primary
                if (!primaryAuthors.Any() && authorNamesFromSearch.Any())
                {
                    primaryAuthors.AddRange(authorNamesFromSearch);
                    contributors.Clear();
                }

                candidates.Add(new CandidateBook
                {
                    WorkKey = workKey,
                    Title = title ?? "Unknown",
                    PrimaryAuthors = primaryAuthors.Distinct().ToList(),
                    Contributors = contributors.Distinct().ToList(),
                    FirstPublishYear = firstPublishYear,
                    CoverId = coverId
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[OpenLibrary] Error deep fetching doc: {ex.Message}");
            }
        });

        await Task.WhenAll(tasks);

        var rankedResults = RankAndDeduplicate(candidates, parameters);
        
        return rankedResults.Take(5).Select(c => new BookResult
        {
            Title = c.Title,
            Author = FormatAuthors(c),
            FirstPublishYear = c.FirstPublishYear,
            CoverUrl = c.CoverId != null ? $"https://covers.openlibrary.org/b/id/{c.CoverId}-M.jpg" : null
        });
    }

    private async Task<string?> GetAuthorNameAsync(string authorKey)
    {
        if (_authorCache.TryGetValue(authorKey, out var cachedName))
        {
            return cachedName;
        }

        try
        {
            var response = await _httpClient.GetAsync($"{authorKey}.json");
            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadFromJsonAsync<JsonElement>();
                if (content.TryGetProperty("name", out var nameProp))
                {
                    var name = nameProp.GetString();
                    if (!string.IsNullOrEmpty(name))
                    {
                        _authorCache[authorKey] = name;
                        return name;
                    }
                }
            }
        }
        catch { }
        return null;
    }

    private string FormatAuthors(CandidateBook book)
    {
        var parts = new List<string>();
        if (book.PrimaryAuthors.Any())
        {
            parts.Add($"{string.Join(", ", book.PrimaryAuthors)} (Primary)");
        }
        if (book.Contributors.Any())
        {
            parts.Add($"{string.Join(", ", book.Contributors)} (Contributor)");
        }
        return string.Join("; ", parts);
    }

    private List<CandidateBook> RankAndDeduplicate(IEnumerable<CandidateBook> candidates, SearchParameters parameters)
    {
        var normParamTitle = NormalizeString(parameters.Title ?? string.Join(" ", parameters.Keywords));
        var normParamAuthor = NormalizeString(parameters.Author ?? "");

        var grouped = candidates.GroupBy(c => c.WorkKey).Select(g => g.First()); // deduplicate

        foreach (var c in grouped)
        {
            var normTitle = NormalizeString(c.Title);
            var isExactTitle = !string.IsNullOrEmpty(normParamTitle) && normTitle == normParamTitle;
            var isNearTitle = !string.IsNullOrEmpty(normParamTitle) && (normTitle.Contains(normParamTitle) || normParamTitle.Contains(normTitle));

            var hasPrimaryAuthor = !string.IsNullOrEmpty(normParamAuthor) && c.PrimaryAuthors.Any(a => NormalizeString(a).Contains(normParamAuthor));
            var hasContributor = !string.IsNullOrEmpty(normParamAuthor) && c.Contributors.Any(a => NormalizeString(a).Contains(normParamAuthor));

            // Matching Hierarchy
            if (!string.IsNullOrEmpty(normParamTitle) && !string.IsNullOrEmpty(normParamAuthor))
            {
                if (isExactTitle && hasPrimaryAuthor) c.Rank = 1;
                else if (isExactTitle && hasContributor) c.Rank = 2;
                else if (isNearTitle && hasPrimaryAuthor) c.Rank = 3;
                else if (isNearTitle && hasContributor) c.Rank = 4;
                else if (hasPrimaryAuthor) c.Rank = 5; // Author only fallback
                else c.Rank = 6;
            }
            else if (!string.IsNullOrEmpty(normParamTitle)) // Title only search
            {
                if (isExactTitle) c.Rank = 1;
                else if (isNearTitle) c.Rank = 3;
                else c.Rank = 6;
            }
            else if (!string.IsNullOrEmpty(normParamAuthor)) // Author only search
            {
                if (hasPrimaryAuthor) c.Rank = 1;
                else if (hasContributor) c.Rank = 2;
                else c.Rank = 6;
            }
            else
            {
                c.Rank = 6;
            }
        }

        return grouped.OrderBy(c => c.Rank).ToList();
    }

    private string NormalizeString(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        
        var normalizedString = input.Normalize(NormalizationForm.FormD);
        var stringBuilder = new StringBuilder();

        foreach (var c in normalizedString)
        {
            var unicodeCategory = CharUnicodeInfo.GetUnicodeCategory(c);
            if (unicodeCategory != UnicodeCategory.NonSpacingMark && !char.IsPunctuation(c))
            {
                stringBuilder.Append(c);
            }
        }

        return stringBuilder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant().Trim();
    }

    private class CandidateBook
    {
        public string WorkKey { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public List<string> PrimaryAuthors { get; set; } = new();
        public List<string> Contributors { get; set; } = new();
        public string? FirstPublishYear { get; set; }
        public string? CoverId { get; set; }
        public int Rank { get; set; } = int.MaxValue;
    }
}
