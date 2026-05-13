import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StreamableHTTPClientTransport } from "@modelcontextprotocol/sdk/client/streamableHttp.js";

class McpService {
  private client: Client | null = null;

  async connect() {
    // Reset any stale client so we always re-attempt the full handshake
    this.client = null;

    const transport = new StreamableHTTPClientTransport(
      new URL("http://localhost:5179/mcp")
    );

    const client = new Client(
      { name: "FindThatBook-Client", version: "1.0.0" },
      { capabilities: {} }
    );

    await client.connect(transport);
    this.client = client; // Only assign after successful connect
    console.log("Connected to MCP Server");
  }

  async searchLibrary(messyQuery: string, onProgress?: (message: string) => void) {
    if (!this.client) await this.connect();

    // Emit a progress message for UI feedback before the call
    if (onProgress) {
      onProgress("Searching library...");
    }

    console.log("Calling search_library tool...");
    const result = await this.client!.callTool({
      name: "search_library",
      arguments: { messyQuery: messyQuery },
    }, undefined, { timeout: 120000 });

    console.log("[MCP] Raw result:", JSON.stringify(result, null, 2));

    // The result from the .NET backend is wrapped in MCP content format
    if (result.isError) {
      const errorText = result.content?.[0]?.type === "text"
        ? (result.content[0] as { type: "text"; text: string }).text
        : "Unknown server error";
      console.error("[MCP] Tool error:", errorText);
      throw new Error(errorText);
    }

    if (result.content && (result.content[0] as { type: string }).type === "text") {
      const text = (result.content[0] as { type: "text"; text: string }).text;
      console.log("[MCP] Text content:", text);
      try {
        return JSON.parse(text);
      } catch {
        // The SDK might serialize the object list as a plain string representation
        console.error("[MCP] Failed to parse as JSON:", text);
        return [];
      }
    }
    return [];
  }
}

export const mcpService = new McpService();
