# FindThatBook 📚

FindThatBook is an intelligent book search application designed to help readers find books based on "messy", inconsistent, or half-remembered queries. It leverages the Gemini API for natural language understanding and the Open Library API for canonical book data.

## Features Implemented
- **AI-Powered Query Extraction**: Uses Gemini (`gemini-2.5-flash`) with high temperature (0.7) to creatively parse messy user inputs into structured search parameters (Title, Author, Keywords) including title inference.
- **Deep Canonical Fetching**: Queries Open Library's `/search.json` and deep-fetches metadata from `/works` and `/authors` for the top 7 candidates to retrieve the most accurate attribution.
- **AI Semantic Re-Ranking**: Overrides Open Library's structural keyword matching with a highly deterministic (0.1 temp) AI evaluation step to guarantee semantic relevance.
- **AI Explanations**: Generates concise explanations using Gemini to ground *why* a specific book matched the user's query.
- **Provider Fallback Architecture**: Automatically reroutes traffic to Anthropic's Claude (`claude-haiku-4-5`) if the primary Gemini API hits rate limits (HTTP 429) or quota errors.
- **Per-Phase Sampling Parameters**: Finely tuned Temperature, TopP, and TopK settings are applied differently across the Extraction, Re-Ranking, and Explanation phases.

## Set Up and Running Instructions

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js](https://nodejs.org/) (v18 or higher)
- A [Gemini API Key](https://ai.google.dev/gemini-api/docs/api-key) and an [Anthropic API Key](https://console.anthropic.com/)

### AI API Setup
This project requires both Gemini and Anthropic API keys to support its failover architecture:

1. Navigate to `src/FindThatBook.Server`.
2. Add your keys to `appsettings.json` or preferably use .NET User Secrets to keep them out of source control:
   ```bash
   dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY_HERE" --project src/FindThatBook.Server
   dotnet user-secrets set "Anthropic:ApiKey" "YOUR_ANTHROPIC_API_KEY_HERE" --project src/FindThatBook.Server
   ```

### Running the Application

1. **Start the Backend (.NET Server)**
   Open a terminal in the root directory and run:
   ```bash
   cd src/FindThatBook.Server
   dotnet run
   ```
   The backend will expose an MCP endpoint at `http://localhost:5179/mcp`.

2. **Start the Frontend (React/Vite)**
   Open a new terminal and run:
   ```bash
   cd src/client-app
   npm install
   npm run dev
   ```
   The React app will be available at `http://localhost:5173`.

## Overview of Implementation
The application is split into a React frontend and a .NET backend that communicates via the **Model Context Protocol (MCP)** using the official `@modelcontextprotocol/sdk` and `ModelContextProtocol.AspNetCore`.

1. **Frontend**: A React application connecting via `StreamableHTTPClientTransport`.
2. **Backend**: An MCP Server built in .NET that exposes a `search_library` tool using `[McpServerTool]`.
3. **Services**:
   - `GeminiService`: Primary AI orchestrator. Uses `gemini-2.5-flash` with per-phase sampling parameters.
   - `ClaudeService`: Dumb HTTP fallback service used by `GeminiService` on quota exhaustion.
   - `OpenLibraryService`: Handles API fetching, canonical deduplication, and limits deep-fetching to the top 7 candidates.

## Assumptions and Design Decisions
- **MCP Protocol**: Using MCP natively via the SDK replaces manual SSE/JSON-RPC routing, making the tool robust and standard-compliant for integration into broader AI agent ecosystems.
- **Deep Fetching Limit**: Open Library does not have a bulk fetch endpoint. We limit the deep-fetch pool to the top 7 results to keep the network footprint under ~30 requests per search, preventing timeouts.
- **Failover Architecture**: Free-tier APIs easily hit quota limits during parallel tasks (like Phase 5's explanations). The injected `IClaudeService` acts as a seamless interceptor for 429s.

## Explanation of Testing Strategy
- **Manual End-to-End Testing**: Validated the full pipeline using varied query types:
  - *Sparse/Partial:* e.g., `tale two cities dickens`
  - *Character Hints:* e.g., `that horror book where the hotel is haunted by king`
  - *Contributor Distinctions:* e.g., `dixon hobbit graphic novel`
  - *Dense/Noisy:* e.g., `frankenstein shelley 1818 text penguin classics paperback edition`
  - *Author-only:* e.g., `isaac asimov`
- **Data Integrity Validation**: Verified that the hierarchical matching correctly groups primary authors and contributors by observing the output of the `GeminiService` explanations.

## Future Improvements (With More Time)
- **Advanced Caching**: Replace the in-memory cache with a distributed cache (like Redis) to store Open Library canonical works and author details across sessions.
- **Robust Error Handling**: Implement retry policies (using Polly) for the Open Library HTTP requests to gracefully handle temporary API rate limits or outages.
- **Enhanced AI Parsing**: Use Structured Outputs/JSON Schema natively in the Gemini API call to guarantee the returned parameters perfectly match the expected extraction schema 100% of the time, avoiding manual string parsing.
- **Pagination**: Implement frontend pagination and continuous loading to fetch the next batch of 15 results from Open Library if the user doesn't find what they are looking for in the first batch.
