namespace Booking.Api.Models;

/// <summary>موجودیت پایه با timestamps — معادل { timestamps: true } در TypeORM.</summary>
public abstract class BaseEntity
{
    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
