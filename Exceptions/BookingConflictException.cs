namespace Booking.Api.Exceptions;

/// <summary>
/// خطای تداخل زمانی — معادل BookingConflictException (ConflictException با 409) در NestJS.
/// </summary>
public class BookingConflictException : ApiException
{
    public BookingConflictException(string resourceId)
        : base(409, $"در بازه زمانی درخواستی، منبع \"{resourceId}\" قبلاً رزرو شده است. لطفاً زمان دیگری انتخاب کنید.")
    {
    }
}
