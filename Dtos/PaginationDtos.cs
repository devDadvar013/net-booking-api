namespace Booking.Api.Dtos;

/// <summary>پارامترهای لیست — معادل ListBookingsRequest در Laravel.</summary>
public class ListBookingsQuery
{
    public string? Page { get; set; }
    public string? Limit { get; set; }
    public string? ResourceId { get; set; }
    public string? Status { get; set; }
}

/// <summary>پاسخ صفحه‌بندی‌شده — { data, meta } دقیقاً مثل خروجی Laravel.</summary>
public class BookingListResponse
{
    public List<BookingResponse> Data { get; set; } = new();
    public BookingListMeta Meta { get; set; } = new();
}

public class BookingListMeta
{
    public int Page { get; set; }
    public int Limit { get; set; }
    public int TotalItems { get; set; }
    public int TotalPages { get; set; }
}
