using FindThatBook.Core.Models;

namespace FindThatBook.Core.Interfaces;

public interface IMcpTool
{
    string Name { get; }
    string Description { get; }
    object ParametersSchema { get; }
    Task<object> ExecuteAsync(IDictionary<string, object> arguments, Func<string, Task> onProgress);
}
