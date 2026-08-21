using NpgsqlTypes;

namespace Booking.Api.Models;

/// <summary>
/// وضعیت رزرو — معادل enum BookingStatus در نسخه NestJS/Laravel.
/// مقدارهای [PgName] نام دقیق label های enum در PostgreSQL هستند
/// (bookings_status_enum با مقادیر lowercase).
/// </summary>
public enum BookingStatus
{
    [PgName("pending")] Pending,
    [PgName("confirmed")] Confirmed,
    [PgName("cancelled")] Cancelled,
    [PgName("expired")] Expired,
}
