using System.Text.Json.Serialization;

namespace Booking.Api.Dtos;

/// <summary>
/// پاسخ /setup — کلیدها دقیقاً مطابق خروجی SetupController در Laravel
/// (snake_case: ok، exit_code، mode، duration_seconds، output).
/// </summary>
public class SetupResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("exit_code")] public int ExitCode { get; set; }
    [JsonPropertyName("mode")] public string Mode { get; set; } = string.Empty;
    [JsonPropertyName("duration_seconds")] public double DurationSeconds { get; set; }
    [JsonPropertyName("output")] public string Output { get; set; } = string.Empty;
}
