namespace FindThatBook.Core.Models;

public class LlmSettings
{
    // Extraction — confident title inference from messy queries
    public float ExtractionTemperature { get; set; } = 0.7f;
    public float ExtractionTopP { get; set; } = 0.95f;
    public int ExtractionTopK { get; set; } = 40;

    // Rerank — deterministic ordering
    public float RerankTemperature { get; set; } = 0.1f;
    public float RerankTopP { get; set; } = 0.90f;
    public int RerankTopK { get; set; } = 20;

    // Explanation — fluent but grounded prose
    public float ExplanationTemperature { get; set; } = 0.3f;
    public float ExplanationTopP { get; set; } = 0.90f;
    public int ExplanationTopK { get; set; } = 40;
}
