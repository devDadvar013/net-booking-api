namespace Booking.Api.Dtos;

/// <summary>بدنه ایجاد رزرو — فیلدها camelCase هستند (مطابق CreateBookingRequest در NestJS).</summary>
public class CreateBookingRequest
{
    public string? ResourceId { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerEmail { get; set; }
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
}

/// <summary>خروجی یک رزرو با کلیدهای camelCase (مطابق خروجی toArray در مدل Laravel).</summary>
public class BookingResponse
{
    public string Id { get; set; } = string.Empty;
    public string ResourceId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public DateTimeOffset StartTime { get; set; }
    public DateTimeOffset EndTime { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public static BookingResponse From(Models.Booking b) => new()
    {
        Id = b.Id.ToString(),
        ResourceId = b.ResourceId,
        CustomerName = b.CustomerName,
        CustomerEmail = b.CustomerEmail,
        StartTime = b.StartTime,
        EndTime = b.EndTime,
        Status = b.Status.ToString().ToLowerInvariant(),
        ExpiresAt = b.ExpiresAt,
        CreatedAt = b.CreatedAt,
        UpdatedAt = b.UpdatedAt,
    };
}
