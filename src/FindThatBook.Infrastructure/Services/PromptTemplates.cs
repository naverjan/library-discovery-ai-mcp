namespace FindThatBook.Infrastructure.Services;

public static class PromptTemplates
{
    public static string ExtractParameters(string messyQuery)
    {
        return $@"Analyze this book search query. The user may be describing a book without knowing the
exact title. Follow these rules strictly:

1. TITLE INFERENCE: If you can confidently infer the specific book being described,
   set ""title"" to that inferred title (e.g., ""that book with the haunted hotel by King""
   → ""The Shining""). If you cannot confidently identify a specific title, set null.

2. AUTHOR EXTRACTION: Extract the author's full name only when unambiguously referenced
   as a person. Do NOT treat descriptive words that happen to match a surname as author
   names. If the author is implied by an inferred title, still include them in author.

3. KEYWORDS: Include only terms NOT already captured in title or author. If title and
   author are confidently set, keywords can be empty.

Return ONLY a JSON object — no explanation, no markdown, no backticks:
{{ ""title"": string|null, ""author"": string|null, ""keywords"": [string] }}

Query: {messyQuery}";
    }

    public static string GenerateExplanation(string messyQuery, string title, string author, string? year)
    {
        return $@"Explain in 1-2 sentences why this book matches the user's query.
Explicitly highlight whether the author is a Primary Author or a Contributor.
Query: {messyQuery}
Matched Book: {title} by {author} ({year})
Explanation:";
    }

    public static string Rerank(string messyQuery, string candidateList)
    {
        return $@"The user searched for: ""{messyQuery}""

Here are the candidate books found (index starting at 0):
{candidateList}
Re-order these candidates from most to least relevant to the user's query.
Consider the full semantic meaning of the query, not just keyword overlap.
A word that looks like a surname (e.g. ""king"") may refer to a famous author
(Stephen King) rather than a literal match against any author named ""King"".
Prefer specific books over anthologies or collections unless the query implies a collection.

Return ONLY a JSON array of the original indexes in your preferred order.
Example: [2,0,3,1]
No explanation. No markdown. No backticks.";
    }
}
