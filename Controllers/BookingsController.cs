using Booking.Api.Dtos;
using Booking.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Booking.Api.Controllers;

[ApiController]
[Route("bookings")]
public class BookingsController : ControllerBase
{
    private readonly BookingService _bookings;

    public BookingsController(BookingService bookings) => _bookings = bookings;

    // POST /bookings
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateBookingRequest dto)
    {
        var booking = await _bookings.CreateAsync(dto);
        return StatusCode(StatusCodes.Status201Created, booking);
    }

    // GET /bookings?page=1&limit=10&resourceId=room-1&status=confirmed
    [HttpGet]
    public Task<BookingListResponse> List([FromQuery] ListBookingsQuery query) =>
        _bookings.ListAsync(query);

    // GET /bookings/resources — قبل از {id} ثبت شده تا با آن اشتباه گرفته نشود
    [HttpGet("resources")]
    public Task<List<string>> Resources() => _bookings.GetResourcesAsync();

    // GET /bookings/availability/{resourceId}?date=YYYY-MM-DD
    [HttpGet("availability/{resourceId}")]
    public Task<List<BookingResponse>> Availability(string resourceId, [FromQuery] string? date) =>
        _bookings.GetAvailabilityAsync(resourceId, date);

    // GET /bookings/{id}
    [HttpGet("{id}")]
    public Task<BookingResponse> Get(string id) => _bookings.FindOneAsync(id);

    // PATCH /bookings/{id}/confirm
    [HttpPatch("{id}/confirm")]
    public Task<BookingResponse> Confirm(string id) => _bookings.ConfirmAsync(id);

    // PATCH /bookings/{id}/cancel
    [HttpPatch("{id}/cancel")]
    public Task<BookingResponse> Cancel(string id) => _bookings.CancelAsync(id);
}
