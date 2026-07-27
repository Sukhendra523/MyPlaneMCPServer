using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PlaneMCPServer.Models;

namespace PlaneMCPServer;

public sealed class PlaneApiService
{
    private const int PageSize = 100;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<PlaneApiService> _logger;
    private readonly string _baseUrl;
    private readonly string _workspace;
    private readonly string _projectId;
    private readonly string _apiKey;

    public PlaneApiService(IHttpClientFactory httpClientFactory, ILogger<PlaneApiService> logger, string baseUrl, string workspace, string projectId, string apiKey)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _baseUrl = baseUrl.TrimEnd('/');
        _workspace = workspace;
        _projectId = projectId;
        _apiKey = apiKey;
    }

    public Task<IReadOnlyList<PlaneState>> GetProjectStatusesAsync(CancellationToken cancellationToken = default) =>
        GetCollectionAsync<PlaneState>($"/api/v1/workspaces/{_workspace}/projects/{_projectId}/states/", cancellationToken);

    /// <summary>
    /// Searches the configured project. Plane's workspace search is used first, then a local
    /// paginated-project search ensures recently created or not-yet-indexed items are not missed.
    /// </summary>
    public async Task<IReadOnlyList<PlaneWorkItem>> SearchWorkItemsAsync(string searchTerm, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(searchTerm);
        var normalizedTerm = searchTerm.Trim();
        var indexedResults = await GetCollectionAsync<PlaneWorkItem>(
            $"/api/v1/workspaces/{_workspace}/work-items/search/?search={Uri.EscapeDataString(normalizedTerm)}&project={_projectId}", cancellationToken);

        if (indexedResults.Count > 0)
            return indexedResults;

        // Plane's search index can lag behind newly created work items. Fall back to the source
        // data so a search never incorrectly reports no project matches because of that delay.
        _logger.LogInformation("Plane search returned no indexed results for '{SearchTerm}'. Falling back to a paginated project search.", normalizedTerm);
        var projectItems = await GetAllWorkItemsAsync(cancellationToken);
        return projectItems
            .Where(item => Contains(item.Name, normalizedTerm)
                        || Contains(item.DescriptionHtml, normalizedTerm)
                        || Contains(item.DescriptionText, normalizedTerm))
            .ToList();
    }

    public async Task<IReadOnlyList<PlaneWorkItem>> GetAllWorkItemsAsync(CancellationToken cancellationToken = default)
    {
        var allItems = new List<PlaneWorkItem>();
        string? cursor = null;
        var visitedCursors = new HashSet<string>(StringComparer.Ordinal);

        do
        {
            var path = $"/api/v1/workspaces/{_workspace}/projects/{_projectId}/work-items/?per_page={PageSize}";
            if (!string.IsNullOrWhiteSpace(cursor)) path += $"&cursor={Uri.EscapeDataString(cursor)}";

            var page = await GetAsync<PlanePage<PlaneWorkItem>>(path, cancellationToken);
            allItems.AddRange(page.Results);
            _logger.LogInformation("Retrieved {PageCount} work items; {TotalCount} accumulated.", page.Results.Count, allItems.Count);

            cursor = page.HasNextPage ? page.NextCursor : null;
            if (!string.IsNullOrWhiteSpace(cursor) && !visitedCursors.Add(cursor))
                throw new PlaneApiException(HttpStatusCode.BadGateway, "Plane returned a repeated pagination cursor. Please try again later.");
        }
        while (!string.IsNullOrWhiteSpace(cursor));

        return allItems;
    }

    public async Task<PlaneWorkItem> CreateWorkItemAsync(CreatePlaneWorkItemRequest request, CancellationToken cancellationToken = default)
    {
        const string path = "/api/v1/workspaces/{workspace}/projects/{projectId}/work-items/";
        return await SendAsync<PlaneWorkItem>(HttpMethod.Post,
            path.Replace("{workspace}", _workspace).Replace("{projectId}", _projectId), request, cancellationToken);
    }

    private async Task<IReadOnlyList<T>> GetCollectionAsync<T>(string path, CancellationToken cancellationToken)
    {
        var json = await GetJsonAsync(path, cancellationToken);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind == JsonValueKind.Array)
            return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? [];

        return JsonSerializer.Deserialize<PlanePage<T>>(json, JsonOptions)?.Results
            ?? throw new PlaneApiException(HttpStatusCode.BadGateway, "Plane returned an unexpected list response.");
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        var json = await GetJsonAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<T>(json, JsonOptions)
            ?? throw new PlaneApiException(HttpStatusCode.BadGateway, "Plane returned an empty or invalid response.");
    }

    private async Task<string> GetJsonAsync(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        using var response = await SendAsync(request, cancellationToken);
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object requestBody, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(requestBody) };
        using var response = await SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonSerializer.Deserialize<T>(json, JsonOptions)
            ?? throw new PlaneApiException(HttpStatusCode.BadGateway, "Plane returned an empty or invalid response.");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient();
        client.BaseAddress = new Uri(_baseUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.TryAddWithoutValidation("X-API-Key", _apiKey);

        try
        {
            var response = await client.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode) return response;

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning("Plane request {Method} {Path} failed with {StatusCode}. Response: {ResponseBody}", request.Method, request.RequestUri, (int)response.StatusCode, body[..Math.Min(body.Length, 500)]);
            response.Dispose();
            throw new PlaneApiException(response.StatusCode, GetHelpfulError(response.StatusCode));
        }
        catch (PlaneApiException) { throw; }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PlaneApiException(HttpStatusCode.GatewayTimeout, "The Plane API timed out. Please try again.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Unable to reach the Plane API.");
            throw new PlaneApiException(HttpStatusCode.BadGateway, "Could not reach the Plane API. Check the server URL and your network connection.", ex);
        }
    }

    private static string GetHelpfulError(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Plane rejected the API credentials. Check PlaneAPIKey and its permissions.",
        HttpStatusCode.NotFound => "Plane could not find the configured workspace, project, or requested item.",
        HttpStatusCode.TooManyRequests => "Plane rate-limited this request. Please wait briefly and try again.",
        HttpStatusCode.BadRequest => "Plane rejected the request. Check the work item data and status ID.",
        _ when (int)statusCode >= 500 => "Plane is currently unavailable. Please try again later.",
        _ => $"Plane returned an unexpected HTTP {(int)statusCode} error."
    };

    private static bool Contains(string? value, string searchTerm) =>
        value?.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) == true;
}
