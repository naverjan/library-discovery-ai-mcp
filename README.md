# FindThatBook 📚

FindThatBook is an intelligent book search application designed to help readers find books based on "messy", inconsistent, or half-remembered queries. It leverages the Gemini API for natural language understanding and the Open Library API for canonical book data.

## Features Implemented
- **AI-Powered Query Extraction**: Uses Gemini (`gemini-2.5-flash`) to parse messy user inputs into structured search parameters (Title, Author, Keywords).
- **Deep Canonical Fetching**: Queries Open Library's `/search.json` and fetches deeper metadata from `/works/{work_id}.json` and `/authors/{author_id}.json` to retrieve the most accurate data.
- **Hierarchical Matching Algorithm**: Ranks results rigorously based on exact/near title matches and distinguishes between Primary Authors and Contributors.
- **AI Explanations**: Generates concise, 1-2 sentence explanations using Gemini to ground *why* a specific book matched the user's query, explicitly calling out primary authors versus contributors.
- **String Normalization & Deduplication**: Normalizes search terms (lowercase, removing diacritics/punctuation) and deduplicates results by canonical work keys.

## Set Up and Running Instructions

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js](https://nodejs.org/) (v18 or higher)
- A [Gemini API Key](https://ai.google.dev/gemini-api/docs/api-key) (Free tier available)

### AI API Setup (Gemini)
This project uses the Gemini API. To set up your API key:

1. Navigate to `src/FindThatBook.Server`.
2. Open or create `appsettings.Development.json` (or `appsettings.json`) and add your API key:
   ```json
   {
     "Gemini": {
       "ApiKey": "YOUR_GEMINI_API_KEY_HERE"
     }
   }
   ```
   *Alternatively, you can use .NET User Secrets to keep your key out of source control:*
   ```bash
   dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY_HERE" --project src/FindThatBook.Server
   ```

### Running the Application

1. **Start the Backend (.NET Server)**
   Open a terminal in the root directory and run:
   ```bash
   cd src/FindThatBook.Server
   dotnet run
   ```
   The backend (which includes the MCP server) will start, usually on `http://localhost:5179`.

2. **Start the Frontend (React/Vite)**
   Open a new terminal and run:
   ```bash
   cd src/client-app
   npm install
   npm run dev
   ```
   The React app will be available at the local URL provided by Vite (usually `http://localhost:5173`).

## Overview of Implementation
The application is split into a React frontend and a .NET backend that communicates via the Model Context Protocol (MCP) using Server-Sent Events (SSE). 

1. **Frontend**: A React application that takes user input and connects to the backend MCP server.
2. **Backend**: An MCP Server built in .NET that exposes a `search_library` tool.
3. **Services**:
   - `GeminiService`: Handles the AI parsing of the query and the generation of the match explanations. It uses `gemini-2.5-flash` via the `v1beta` endpoint.
   - `OpenLibraryService`: Handles fetching from Open Library, caching author details, normalizing strings, distinguishing authors from contributors, and applying the matching hierarchy.

## Assumptions and Design Decisions
- **AI Model Selection**: I used `gemini-2.5-flash` over older models (like 1.5) as it is the currently supported standard for the `generateContent` method on the `v1beta` API in this environment.
- **Deep Fetching Limit**: Open Library does not have a bulk fetch endpoint for `/works`. To prevent the app from timing out or hitting rate limits, the service initially limits `/search.json` results to the top 15 matches, and then fetches the deep canonical details for those 15 in parallel.
- **In-Memory Caching**: Implemented a simple `ConcurrentDictionary` to cache author names retrieved from `/authors/{key}.json` to avoid redundant API calls across searches.
- **MCP Protocol**: Using MCP (Model Context Protocol) allows the backend tools to be highly decoupled from the frontend, making it easy to swap frontends or use the tool directly via other AI agents.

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
