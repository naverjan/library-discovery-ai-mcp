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
        var candidates = new ConcurrentBag<CandidateBook>();

        // --- Regular search ---
        var regularDocs = await FetchRegularSearchResults(parameters);
        var topDocs = regularDocs.Take(7).ToList();
        var regularTasks = topDocs.Select(doc => DeepFetchCandidate(doc, candidates));

        // --- Author-only search via /authors/{key}/works.json ---
        var authorWorksTasks = new List<Task>();
        if (parameters.Title == null && parameters.Author != null)
        {
            authorWorksTasks.Add(FetchAuthorWorksAsync(parameters.Author, candidates));
        }

        await Task.WhenAll(regularTasks.Concat(authorWorksTasks));

        var rankedResults = RankAndDeduplicate(candidates, parameters);
        
        return rankedResults.Take(5).Select(c => new BookResult
        {
            Title = c.Title,
            Author = FormatAuthors(c),
            FirstPublishYear = c.FirstPublishYear,
            CoverUrl = c.CoverId != null ? $"https://covers.openlibrary.org/b/id/{c.CoverId}-M.jpg" : null,
            OpenLibraryId = ExtractOpenLibraryId(c.WorkKey)
        });
    }

    /// <summary>
    /// Extracts the OpenLibrary work ID from a work key.
    /// e.g. "/works/OL12345W" → "OL12345W"
    /// </summary>
    private string? ExtractOpenLibraryId(string? workKey)
    {
        if (string.IsNullOrEmpty(workKey)) return null;
        var lastSlash = workKey.LastIndexOf('/');
        return lastSlash >= 0 ? workKey[(lastSlash + 1)..] : workKey;
    }

    /// <summary>
    /// Performs the standard /search.json query and returns the raw docs array.
    /// </summary>
    private async Task<List<JsonElement>> FetchRegularSearchResults(SearchParameters parameters)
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
            return new List<JsonElement>();
        }

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"[OpenLibrary] Error: {response.StatusCode}");
            return new List<JsonElement>();
        }

        var content = await response.Content.ReadFromJsonAsync<JsonElement>();
        if (!content.TryGetProperty("docs", out var docs))
        {
            return new List<JsonElement>();
        }

        var searchResults = docs.EnumerateArray().ToList();
        Console.WriteLine($"[OpenLibrary] Fetched top {searchResults.Count} results for deep processing.");
        return searchResults;
    }

    /// <summary>
    /// For author-only queries: resolve the author key via /search.json?author=X&amp;limit=1,
    /// then fetch their works via /authors/{key}/works.json and deep-fetch each into the candidate pool.
    /// </summary>
    private async Task FetchAuthorWorksAsync(string authorName, ConcurrentBag<CandidateBook> candidates)
    {
        try
        {
            var encodedAuthor = Uri.EscapeDataString(authorName);
            Console.WriteLine($"[OpenLibrary] Author-only query: resolving author key for '{authorName}'...");

            // Step 1: Resolve author key via search
            var searchResponse = await _httpClient.GetAsync($"/search.json?author={encodedAuthor}&limit=1");
            if (!searchResponse.IsSuccessStatusCode) return;

            var searchContent = await searchResponse.Content.ReadFromJsonAsync<JsonElement>();
            if (!searchContent.TryGetProperty("docs", out var docs)) return;

            var firstDoc = docs.EnumerateArray().FirstOrDefault();
            if (firstDoc.ValueKind == JsonValueKind.Undefined) return;

            if (!firstDoc.TryGetProperty("author_key", out var authorKeys)) return;
            var authorKey = authorKeys.EnumerateArray().FirstOrDefault().GetString();
            if (string.IsNullOrEmpty(authorKey)) return;

            Console.WriteLine($"[OpenLibrary] Resolved author key: /authors/{authorKey}");

            // Step 2: Fetch works via /authors/{key}/works.json
            var worksResponse = await _httpClient.GetAsync($"/authors/{authorKey}/works.json?limit=15");
            if (!worksResponse.IsSuccessStatusCode) return;

            var worksContent = await worksResponse.Content.ReadFromJsonAsync<JsonElement>();
            if (!worksContent.TryGetProperty("entries", out var entries)) return;

            Console.WriteLine($"[OpenLibrary] Fetched {entries.GetArrayLength()} works for author {authorKey}.");

            // Step 3: Deep-fetch each work into candidates
            var tasks = entries.EnumerateArray().Select(async entry =>
            {
                try
                {
                    var workKey = entry.TryGetProperty("key", out var k) ? k.GetString() : null;
                    if (string.IsNullOrEmpty(workKey)) return;

                    var title = entry.TryGetProperty("title", out var t) ? t.GetString() : "Unknown";

                    // Get cover ID from covers array if available
                    string? coverId = null;
                    if (entry.TryGetProperty("covers", out var covers))
                    {
                        var firstCover = covers.EnumerateArray().FirstOrDefault();
                        if (firstCover.ValueKind == JsonValueKind.Number)
                        {
                            coverId = firstCover.GetInt32().ToString();
                        }
                    }

                    // Deep fetch the work for author details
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
                    foreach (var pk in primaryAuthorKeys)
                    {
                        var name = await GetAuthorNameAsync(pk);
                        if (!string.IsNullOrEmpty(name))
                        {
                            primaryAuthors.Add(name);
                        }
                    }

                    // Attempt to get first_publish_year from the work's first edition
                    string? firstPublishYear = null;
                    if (workContent.TryGetProperty("first_publish_date", out var fpd))
                    {
                        firstPublishYear = fpd.GetString();
                    }

                    candidates.Add(new CandidateBook
                    {
                        WorkKey = workKey!,
                        Title = title ?? "Unknown",
                        PrimaryAuthors = primaryAuthors.Distinct().ToList(),
                        Contributors = new List<string>(),
                        FirstPublishYear = firstPublishYear,
                        CoverId = coverId
                    });
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[OpenLibrary] Error deep-fetching author work: {ex.Message}");
                }
            });

            await Task.WhenAll(tasks);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[OpenLibrary] Error in author-only search: {ex.Message}");
        }
    }

    /// <summary>
    /// Deep-fetches a single search result doc into a CandidateBook and adds it to the pool.
    /// </summary>
    private async Task DeepFetchCandidate(JsonElement doc, ConcurrentBag<CandidateBook> candidates)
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
