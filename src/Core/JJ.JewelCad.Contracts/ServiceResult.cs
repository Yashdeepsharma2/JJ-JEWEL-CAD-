namespace JJ.JewelCad.Contracts;

public sealed class ServiceError
{
    public ServiceError(string code, string message, bool isTransient = false, string? correlationId = null)
    {
        Code = Require(code, nameof(code), 128);
        Message = Require(message, nameof(message), 512);
        IsTransient = isTransient;
        CorrelationId = (correlationId is null || string.IsNullOrWhiteSpace(correlationId)) ? null : Require(correlationId, nameof(correlationId), 160);
    }

    public string Code { get; }
    public string Message { get; }
    public bool IsTransient { get; }
    public string? CorrelationId { get; }

    public string? Validate()
    {
        if (!IsBounded(Code, 128) || !IsBounded(Message, 512) || (CorrelationId is not null && !IsBounded(CorrelationId, 160)))
            return "Service error contains an invalid bounded field.";
        return null;
    }

    private static string Require(string value, string name, int maximumLength) =>
        IsBounded(value, maximumLength) ? value.Trim() : throw new ArgumentException("Value is missing or outside its allowed length.", name);

    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}

public sealed class ServiceResult<T>
{
    private ServiceResult(bool isSuccess, T? value, ServiceError? error)
    {
        IsSuccess = isSuccess;
        Value = value;
        Error = error;
    }

    public bool IsSuccess { get; }
    public T? Value { get; }
    public ServiceError? Error { get; }

    public static ServiceResult<T> Success(T value) => new(true, value, null);
    public static ServiceResult<T> Failure(ServiceError error) => new(false, default, error ?? throw new ArgumentNullException(nameof(error)));
}
