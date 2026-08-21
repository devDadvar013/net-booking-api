using System.Text.Json.Serialization;

namespace Booking.Api.Dtos;

/// <summary>قالب خطای Laravel — { message } یا { message, errors }.</summary>
public class ErrorEnvelope
{
    public string Message { get; set; } = string.Empty;

    // وقتی خطا مربوط به اعتبارسنجی نیست، کلید errors حذف می‌شود
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string[]>? Errors { get; set; }
}
