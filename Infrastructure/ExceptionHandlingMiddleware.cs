using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Booking.Api.Dtos;
using Booking.Api.Exceptions;

namespace Booking.Api.Infrastructure;

/// <summary>
/// معادل ExceptionHandler/AllExceptionsFilter: خطاها را به قالب
/// { message } یا { message, errors } تبدیل می‌کند.
/// </summary>
public sealed class ExceptionHandlingMiddleware
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (ApiException ex)
        {
            context.Response.Clear();
            context.Response.StatusCode = ex.StatusCode;
            context.Response.ContentType = "application/json; charset=utf-8";

            var body = ex.Errors is null
                ? new ErrorEnvelope { Message = ex.Message }
                : new ErrorEnvelope { Message = ex.Message, Errors = ex.Errors };

            await context.Response.WriteAsJsonAsync(body, JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception");

            if (!context.Response.HasStarted)
            {
                context.Response.Clear();
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.WriteAsJsonAsync(
                    new ErrorEnvelope { Message = "Internal server error" },
                    JsonOptions);
            }
        }
    }
}
