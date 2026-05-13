namespace FindThatBook.Core.Models;

public class BookResult
{
    public string Title { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string? FirstPublishYear { get; set; }
    public string? CoverUrl { get; set; }
    public string? Explanation { get; set; }
    public string? OpenLibraryId { get; set; }
}

public class SearchParameters
{
    public string? Title { get; set; }
    public string? Author { get; set; }
    public string[] Keywords { get; set; } = Array.Empty<string>();
}
