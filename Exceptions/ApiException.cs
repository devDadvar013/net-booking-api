namespace Booking.Api.Exceptions;

/// <summary>
/// استثنای API با همان قالب خطای Laravel/NestJS:
/// { message } یا { message, errors } برای خطاهای اعتبارسنجی.
/// </summary>
public class ApiException : Exception
{
    public int StatusCode { get; }

    public Dictionary<string, string[]>? Errors { get; }

    public ApiException(int statusCode, string message)
        : base(message)
    {
        StatusCode = statusCode;
    }

    public ApiException(int statusCode, string message, Dictionary<string, string[]> errors)
        : base(message)
    {
        StatusCode = statusCode;
        Errors = errors;
    }
}
