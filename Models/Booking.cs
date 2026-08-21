namespace Booking.Api.Models;

/// <summary>
/// رزرو — نگاشت مستقیم به جدول bookings موجود در PostgreSQL
/// (که توسط نسخه TypeORM/NestJS ساخته شده است).
/// </summary>
public class Booking : BaseEntity
{
    public Guid Id { get; set; }

    public string ResourceId { get; set; } = string.Empty;

    public string CustomerName { get; set; } = string.Empty;

    public string CustomerEmail { get; set; } = string.Empty;

    public DateTimeOffset StartTime { get; set; }

    public DateTimeOffset EndTime { get; set; }

    public BookingStatus Status { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }
}
