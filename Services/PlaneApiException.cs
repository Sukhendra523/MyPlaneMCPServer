using System.Net;

namespace PlaneMCPServer;

public sealed class PlaneApiException(HttpStatusCode statusCode, string userMessage, Exception? innerException = null)
    : Exception(userMessage, innerException)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
    public string UserMessage { get; } = userMessage;
}
