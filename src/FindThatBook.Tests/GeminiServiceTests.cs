using Moq;
using Moq.Protected;
using FluentAssertions;
using FindThatBook.Core.Interfaces;
using FindThatBook.Core.Models;
using FindThatBook.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using System.Net;
using System.Text.Json;

namespace FindThatBook.Tests.Infrastructure;

public class GeminiServiceTests
{
    private readonly Mock<IConfiguration> _configMock;
    private readonly Mock<IClaudeService> _claudeMock;
    private readonly IOptions<LlmSettings> _llmOptions;
    private readonly string _testApiKey = "test-api-key";

    public GeminiServiceTests()
    {
        _configMock = new Mock<IConfiguration>();
        _configMock.Setup(c => c["Gemini:ApiKey"]).Returns(_testApiKey);
        _claudeMock = new Mock<IClaudeService>();
        _llmOptions = Options.Create(new LlmSettings());
    }

    [Fact]
    public async Task ExtractSearchParametersAsync_ReturnsParameters_WhenApiSucceeds()
    {
        // Arrange
        var expectedJson = """
        {
          "candidates": [
            {
              "content": {
                "parts": [
                  {
                    "text": "{ \"title\": \"The Shining\", \"author\": \"Stephen King\", \"keywords\": [\"hotel\", \"haunted\"] }"
                  }
                ]
              }
            }
          ]
        }
        """;

        var handlerMock = new Mock<HttpMessageHandler>(MockBehavior.Strict);
        handlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.Is<HttpRequestMessage>(req => req.Headers.Contains("x-goog-api-key")),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.OK,
                Content = new StringContent(expectedJson)
            });

        var httpClient = new HttpClient(handlerMock.Object);
        var service = new GeminiService(httpClient, _configMock.Object, _claudeMock.Object, _llmOptions);

        // Act
        var result = await service.ExtractSearchParametersAsync("that hotel book by king");

        // Assert
        result.Should().NotBeNull();
        result.Title.Should().Be("The Shining");
        result.Author.Should().Be("Stephen King");
        result.Keywords.Should().Contain(new[] { "hotel", "haunted" });
    }

    [Fact]
    public async Task ExtractSearchParametersAsync_ReturnsFallback_WhenParsingFails()
    {
        // Arrange
        var invalidResponseJson = """
        {
          "candidates": [
            {
              "content": {
                "parts": [
                  {
                    "text": "I am just an AI and cannot help with that."
                  }
                ]
              }
            }
          ]
        }
        """;

        var handlerMock = new Mock<HttpMessageHandler>(MockBehavior.Strict);
        handlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.OK,
                Content = new StringContent(invalidResponseJson)
            });

        var httpClient = new HttpClient(handlerMock.Object);
        var service = new GeminiService(httpClient, _configMock.Object, _claudeMock.Object, _llmOptions);
        var messyQuery = "something weird";

        // Act
        var result = await service.ExtractSearchParametersAsync(messyQuery);

        // Assert
        result.Should().NotBeNull();
        result.Title.Should().BeNull();
        result.Author.Should().BeNull();
        // Since parsing fails, it falls back to passing the messy query as the single keyword
        result.Keywords.Should().ContainSingle().Which.Should().Be(messyQuery);
    }
    
    [Fact]
    public async Task Constructor_ThrowsArgumentNullException_WhenApiKeyMissing()
    {
        // Arrange
        var emptyConfigMock = new Mock<IConfiguration>();
        emptyConfigMock.Setup(c => c["Gemini:ApiKey"]).Returns((string?)null);
        var httpClient = new HttpClient();

        // Act & Assert
        var action = () => new GeminiService(httpClient, emptyConfigMock.Object, _claudeMock.Object, _llmOptions);
        action.Should().Throw<ArgumentNullException>().WithParameterName("Gemini:ApiKey");
    }
}
