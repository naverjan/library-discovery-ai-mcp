using FindThatBook.Core.Models;

namespace FindThatBook.Core.Interfaces;

public interface IAiService
{
    Task<SearchParameters> ExtractSearchParametersAsync(string messyQuery);
    Task<List<BookResult>> ReRankBooksAsync(string messyQuery, List<BookResult> candidates);
    Task<string> GenerateExplanationAsync(string messyQuery, BookResult matchedBook);
}

public interface ILibraryService
{
    Task<IEnumerable<BookResult>> SearchBooksAsync(SearchParameters parameters);
}
