using Moq;
using Moq.Protected;
using FluentAssertions;
using FindThatBook.Core.Models;
using FindThatBook.Infrastructure.Services;
using System.Net;
using System.Text.Json;

namespace FindThatBook.Tests.Infrastructure;

public class OpenLibraryServiceTests
{
    [Fact]
    public async Task SearchBooksAsync_ReturnsEmpty_WhenApiFails()
    {
        // Arrange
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
                StatusCode = HttpStatusCode.InternalServerError
            });

        var httpClient = new HttpClient(handlerMock.Object)
        {
            BaseAddress = new Uri("https://openlibrary.org/")
        };

        var service = new OpenLibraryService(httpClient);
        var parameters = new SearchParameters { Title = "Test" };

        // Act
        var result = await service.SearchBooksAsync(parameters);

        // Assert
        result.Should().BeEmpty();
    }
}
