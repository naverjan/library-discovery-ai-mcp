namespace FindThatBook.Core.Interfaces;

public interface IClaudeService
{
    Task<string> CallAsync(string prompt, float temperature, int topK);
}
