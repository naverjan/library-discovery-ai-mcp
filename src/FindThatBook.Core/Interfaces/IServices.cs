using FindThatBook.Core.Models;

namespace FindThatBook.Core.Interfaces;

public interface IGeminiService
{
    Task<SearchParameters> ExtractSearchParametersAsync(string messyQuery);
    Task<string> GenerateExplanationAsync(string messyQuery, BookResult matchedBook);
}

public interface ILibraryService
{
    Task<IEnumerable<BookResult>> SearchBooksAsync(SearchParameters parameters);
}
