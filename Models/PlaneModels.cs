using System.Text.Json.Serialization;

namespace PlaneMCPServer.Models;

/// <summary>One page returned by Plane's cursor-based list endpoints.</summary>
public sealed class PlanePage<T>
{
    [JsonPropertyName("next_cursor")]
    public string? NextCursor { get; init; }

    [JsonPropertyName("prev_cursor")]
    public string? PreviousCursor { get; init; }

    [JsonPropertyName("next_page_results")]
    public bool HasNextPage { get; init; }

    [JsonPropertyName("count")]
    public int Count { get; init; }

    [JsonPropertyName("total_results")]
    public int TotalResults { get; init; }

    [JsonPropertyName("results")]
    public List<T> Results { get; init; } = [];
}

/// <summary>A Plane workflow state, such as Backlog or In Progress.</summary>
public sealed class PlaneState
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("group")]
    public string? Group { get; init; }

    [JsonPropertyName("color")]
    public string? Color { get; init; }
}

/// <summary>The fields from a Plane work item that this MCP server exposes.</summary>
public sealed class PlaneWorkItem
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description_html")]
    public string? DescriptionHtml { get; init; }

    [JsonPropertyName("description_stripped")]
    public string? DescriptionText { get; init; }

    [JsonPropertyName("state")]
    public string? StateId { get; init; }

    [JsonPropertyName("priority")]
    public string? Priority { get; init; }

    [JsonPropertyName("sequence_id")]
    public int? SequenceId { get; init; }

    [JsonPropertyName("created_at")]
    public DateTimeOffset? CreatedAt { get; init; }

    [JsonPropertyName("updated_at")]
    public DateTimeOffset? UpdatedAt { get; init; }
}

/// <summary>Typed request body for creating a Plane work item.</summary>
public sealed class CreatePlaneWorkItemRequest
{
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("description_html")]
    public required string DescriptionHtml { get; init; }

    [JsonPropertyName("state")]
    public required string StateId { get; init; }
}

/// <summary>A consistent, AI-readable result returned by every MCP tool.</summary>
public sealed record McpToolResult<T>(bool Success, T? Data, McpToolError? Error)
{
    public static McpToolResult<T> Ok(T data) => new(true, data, null);
    public static McpToolResult<T> Fail(string code, string message) => new(false, default, new McpToolError(code, message));
}

public sealed record McpToolError(string Code, string Message);
