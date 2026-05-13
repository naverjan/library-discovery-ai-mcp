using FindThatBook.Core.Interfaces;
using FindThatBook.Core.Models;
using FindThatBook.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers()
    .AddJsonOptions(options => 
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// LLM sampling parameters
builder.Services.Configure<LlmSettings>(
    builder.Configuration.GetSection("LlmSettings"));

// Infrastructure Services
builder.Services.AddHttpClient<ILibraryService, OpenLibraryService>();
builder.Services.AddHttpClient<IAiService, GeminiService>();
builder.Services.AddHttpClient<IClaudeService, ClaudeService>();

// MCP Server (replaces manual SSE/JSON-RPC controller)
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

// CORS for React frontend
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins("http://localhost:5173") // Vite default
              .AllowAnyHeader()
              .AllowAnyMethod()
              .WithExposedHeaders("Mcp-Session-Id");
    });
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseAuthorization();
app.MapControllers();
app.MapMcp("/mcp").RequireCors();

app.Run();
