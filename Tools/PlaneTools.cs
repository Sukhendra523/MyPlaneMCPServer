using System.ComponentModel;
using ModelContextProtocol.Server;
using PlaneMCPServer.Models;

namespace PlaneMCPServer.Tools;

[McpServerToolType]
public static class PlaneTools
{
    [McpServerTool, Description("Get the available work item statuses, including the ID needed to create a work item.")]
    public static async Task<McpToolResult<IReadOnlyList<PlaneState>>> GetAllWorkItemStatuses(PlaneApiService planeApiService)
    {
        try { return McpToolResult<IReadOnlyList<PlaneState>>.Ok(await planeApiService.GetProjectStatusesAsync()); }
        catch (PlaneApiException ex) { return McpToolResult<IReadOnlyList<PlaneState>>.Fail("plane_api_error", ex.UserMessage); }
        catch (Exception) { return McpToolResult<IReadOnlyList<PlaneState>>.Fail("server_error", "The server could not process Plane's response. Check the MCP server log and try again."); }
    }

    [McpServerTool, Description("Get every work item in the configured Plane project. The server follows all Plane pagination cursors before returning the typed results.")]
    public static async Task<McpToolResult<IReadOnlyList<PlaneWorkItem>>> GetAllWorkItems(PlaneApiService planeApiService)
    {
        try { return McpToolResult<IReadOnlyList<PlaneWorkItem>>.Ok(await planeApiService.GetAllWorkItemsAsync()); }
        catch (PlaneApiException ex) { return McpToolResult<IReadOnlyList<PlaneWorkItem>>.Fail("plane_api_error", ex.UserMessage); }
        catch (Exception) { return McpToolResult<IReadOnlyList<PlaneWorkItem>>.Fail("server_error", "The server could not process Plane's response. Check the MCP server log and try again."); }
    }

    [McpServerTool, Description("Search work items in the configured Plane workspace by words in their names or descriptions. This is read-only and returns typed work item results.")]
    public static async Task<McpToolResult<IReadOnlyList<PlaneWorkItem>>> SearchWorkItems(
        PlaneApiService planeApiService,
        [Description("The text to search for. It must contain at least one non-space character.")] string searchTerm)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
            return McpToolResult<IReadOnlyList<PlaneWorkItem>>.Fail("validation_error", "SearchTerm is required.");

        try { return McpToolResult<IReadOnlyList<PlaneWorkItem>>.Ok(await planeApiService.SearchWorkItemsAsync(searchTerm.Trim())); }
        catch (PlaneApiException ex) { return McpToolResult<IReadOnlyList<PlaneWorkItem>>.Fail("plane_api_error", ex.UserMessage); }
        catch (Exception) { return McpToolResult<IReadOnlyList<PlaneWorkItem>>.Fail("server_error", "The server could not process Plane's response. Check the MCP server log and try again."); }
    }

    [McpServerTool, Description("Create a Plane work item. This changes data. Call only after the user explicitly asked to create it, and set confirmCreate to true only after that confirmation.")]
    public static async Task<McpToolResult<PlaneWorkItem>> CreateWorkItem(
        PlaneApiService planeApiService,
        [Description("The short work item title (1 to 255 characters). ")] string name,
        [Description("The HTML-formatted work item description (up to 10,000 characters). ")] string descriptionHtml,
        [Description("A status UUID from GetAllWorkItemStatuses.")] string statusId,
        [Description("Must be true only when the user explicitly requested this creation. Otherwise no work item is created.")] bool confirmCreate)
    {
        var validationError = ValidateCreateRequest(name, descriptionHtml, statusId, confirmCreate);
        if (validationError is not null) return McpToolResult<PlaneWorkItem>.Fail("validation_error", validationError);

        try
        {
            var request = new CreatePlaneWorkItemRequest { Name = name.Trim(), DescriptionHtml = descriptionHtml.Trim(), StateId = statusId.Trim() };
            return McpToolResult<PlaneWorkItem>.Ok(await planeApiService.CreateWorkItemAsync(request));
        }
        catch (PlaneApiException ex) { return McpToolResult<PlaneWorkItem>.Fail("plane_api_error", ex.UserMessage); }
        catch (Exception) { return McpToolResult<PlaneWorkItem>.Fail("server_error", "The server could not process Plane's response. Check the MCP server log and try again."); }
    }

    private static string? ValidateCreateRequest(string name, string descriptionHtml, string statusId, bool confirmCreate)
    {
        if (!confirmCreate) return "No work item was created: explicit user confirmation is required.";
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 255) return "Name is required and must be 1 to 255 characters.";
        if (string.IsNullOrWhiteSpace(descriptionHtml) || descriptionHtml.Trim().Length > 10_000) return "DescriptionHtml is required and must be 1 to 10,000 characters.";
        if (!Guid.TryParse(statusId, out _)) return "StatusId must be a valid status UUID returned by GetAllWorkItemStatuses.";
        return null;
    }
}
