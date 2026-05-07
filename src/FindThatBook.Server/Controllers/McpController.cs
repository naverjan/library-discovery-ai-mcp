using System.Collections.Concurrent;
using System.Text.Json;
using FindThatBook.Core.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace FindThatBook.Server.Controllers;

[ApiController]
[Route("mcp")]
public class McpController : ControllerBase
{
    private readonly IEnumerable<IMcpTool> _tools;
    private static readonly ConcurrentDictionary<string, StreamWriter> _sessionStreams = new();

    public McpController(IEnumerable<IMcpTool> tools)
    {
        _tools = tools;
    }

    [HttpGet("sse")]
    public async Task GetSse()
    {
        var sessionId = Guid.NewGuid().ToString();
        Response.Headers.Append("Content-Type", "text/event-stream");
        Response.Headers.Append("Cache-Control", "no-cache");
        Response.Headers.Append("Connection", "keep-alive");

        Console.WriteLine($"[MCP] New SSE Session: {sessionId}");

        await using var writer = new StreamWriter(Response.Body);
        _sessionStreams[sessionId] = writer;

        try
        {
            // Initial endpoint event
            var endpointUrl = $"{Request.Scheme}://{Request.Host}/mcp/message?sessionId={sessionId}";
            await writer.WriteAsync($"event: endpoint\ndata: {endpointUrl}\n\n");
            await writer.FlushAsync();

            var tcs = new TaskCompletionSource();
            HttpContext.RequestAborted.Register(() => tcs.TrySetResult());
            await tcs.Task;
        }
        finally
        {
            _sessionStreams.TryRemove(sessionId, out _);
            Console.WriteLine($"[MCP] Session Closed: {sessionId}");
        }
    }

    [HttpPost("message")]
    public async Task<IActionResult> PostMessage([FromQuery] string sessionId, [FromBody] JsonElement message)
    {
        if (!_sessionStreams.TryGetValue(sessionId, out var writer))
        {
            return NotFound("Session not found");
        }

        try 
        {
            var method = message.GetProperty("method").GetString();
            var id = message.TryGetProperty("id", out var idProp) ? idProp.Clone() : (JsonElement?)null;

            Console.WriteLine($"[MCP] Received Method: {method} (Session: {sessionId})");

            if (method == "initialize")
            {
                await SendSseMessage(writer, new
                {
                    jsonrpc = "2.0",
                    id = id,
                    result = new
                    {
                        protocolVersion = "2024-11-05",
                        capabilities = new { tools = new { } },
                        serverInfo = new { name = "FindThatBook-Server", version = "1.0.0" }
                    }
                });
                return Ok();
            }

            if (method == "tools/list")
            {
                await SendSseMessage(writer, new
                {
                    jsonrpc = "2.0",
                    id = id,
                    result = new
                    {
                        tools = _tools.Select(t => new
                        {
                            name = t.Name,
                            description = t.Description,
                            inputSchema = t.ParametersSchema
                        })
                    }
                });
                return Ok();
            }

            if (method == "tools/call")
            {
                var @params = message.GetProperty("params");
                var toolName = @params.GetProperty("name").GetString();
                var argsElement = @params.GetProperty("arguments");
                var args = argsElement.Deserialize<Dictionary<string, object>>();

                Console.WriteLine($"[MCP] Tool Call: {toolName}");
                if (args != null)
                {
                    foreach (var key in args.Keys)
                    {
                        Console.WriteLine($"  Arg: {key} = {args[key]} (Type: {args[key]?.GetType().Name})");
                    }
                }

                var tool = _tools.FirstOrDefault(t => t.Name == toolName);
                if (tool != null)
                {
                    // Run tool in background task so we can return OK for the POST quickly
                    _ = Task.Run(async () =>
                    {
                        try 
                        {
                            Console.WriteLine($"[MCP] Executing Tool: {toolName}");
                            var result = await tool.ExecuteAsync(args ?? new Dictionary<string, object>(), async (progressMessage) => 
                            {
                                await SendSseMessage(writer, new
                                {
                                    jsonrpc = "2.0",
                                    method = "notifications/message",
                                    @params = new { message = progressMessage }
                                });
                            });
                            
                            await SendSseMessage(writer, new
                            {
                                jsonrpc = "2.0",
                                id = id,
                                result = new
                                {
                                    content = new[]
                                    {
                                        new { type = "text", text = JsonSerializer.Serialize(result, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }) }
                                    }
                                }
                            });
                            Console.WriteLine($"[MCP] Tool {toolName} Completed Successfully");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[MCP] Tool {toolName} Failed: {ex.Message}");
                            await SendSseMessage(writer, new
                            {
                                jsonrpc = "2.0",
                                id = id,
                                error = new { code = -32603, message = ex.Message }
                            });
                        }
                    });
                    return Ok();
                }
            }

            return Ok();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[MCP] Message Processing Error: {ex.Message}");
            return BadRequest(new { error = ex.Message });
        }
    }

    private async Task SendSseMessage(StreamWriter writer, object message)
    {
        try 
        {
            var json = JsonSerializer.Serialize(message, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            await writer.WriteAsync($"event: message\ndata: {json}\n\n");
            await writer.FlushAsync();
            Console.WriteLine($"[SSE] Sent: {json.Substring(0, Math.Min(json.Length, 100))}...");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SSE] Send Failed: {ex.Message}");
        }
    }
}
