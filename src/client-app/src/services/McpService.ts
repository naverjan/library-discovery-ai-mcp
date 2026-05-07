import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { SSEClientTransport } from "@modelcontextprotocol/sdk/client/sse.js";
import { z } from "zod";

class McpService {
  private client: Client | null = null;

  async connect() {
    if (this.client) return;

    const transport = new SSEClientTransport(
      new URL("http://localhost:5179/mcp/sse")
    );

    this.client = new Client(
      { name: "FindThatBook-Client", version: "1.0.0" },
      { capabilities: {} }
    );

    await this.client.connect(transport);
    console.log("Connected to MCP Server");
  }

  async searchLibrary(messyQuery: string, onProgress?: (message: string) => void) {
    if (!this.client) await this.connect();

    // Define the schema for our custom notification
    const MessageNotificationSchema = z.object({
      method: z.literal("notifications/message"),
      params: z.object({
        message: z.string()
      })
    });

    // Set the handler using the proper Zod schema
    this.client!.setNotificationHandler(
      MessageNotificationSchema,
      (notification) => {
        console.log("Received MCP Notification:", notification.params);
        if (onProgress) {
          onProgress(notification.params.message);
        }
      }
    );

    console.log("Calling search_library tool...");
    const result = await this.client!.callTool({
      name: "search_library",
      arguments: { messyQuery: messyQuery },
    }, undefined, { timeout: 120000 }); // Pass timeout here as well

    // The result from the .NET backend is wrapped in MCP content format
    if (result.content && result.content[0].type === "text") {
      return JSON.parse(result.content[0].text);
    }
    return [];
  }
}

export const mcpService = new McpService();
