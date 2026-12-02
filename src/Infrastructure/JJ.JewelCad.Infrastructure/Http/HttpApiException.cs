namespace JJ.JewelCad.Infrastructure.Http;

public sealed class HttpApiException : Exception
{
    public HttpApiException(string code, string message, int? statusCode, string? correlationId, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        StatusCode = statusCode;
        CorrelationId = correlationId;
    }

    public string Code { get; }
    public int? StatusCode { get; }
    public string? CorrelationId { get; }
}
