using System.Data;
using System.Globalization;
using System.Net.Mail;
using System.Text.Json;
using Booking.Api.Data;
using Booking.Api.Dtos;
using Booking.Api.Exceptions;
using Booking.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Distributed;
using Npgsql;
using NpgsqlTypes;
using BookingEntity = Booking.Api.Models.Booking;

namespace Booking.Api.Services;

/// <summary>
/// منطق اصلی رزرو — معادل BookingService در نسخه NestJS/Laravel.
/// تضمین عدم تداخل زمانی با تراکنش SERIALIZABLE + قفل ردیف (FOR UPDATE).
/// </summary>
public class BookingService
{
    private readonly AppDbContext _db;
    private readonly IDistributedCache _cache;
    private readonly BookingEmailService _mail;
    private readonly IConfiguration _config;
    private readonly ILogger<BookingService> _logger;

    public BookingService(
        AppDbContext db,
        IDistributedCache cache,
        BookingEmailService mail,
        IConfiguration config,
        ILogger<BookingService> logger)
    {
        _db = db;
        _cache = cache;
        _mail = mail;
        _config = config;
        _logger = logger;
    }

    // ─────────────────────────────────────────────────────────────
    // POST /bookings
    // ─────────────────────────────────────────────────────────────
    public async Task<BookingResponse> CreateAsync(CreateBookingRequest dto)
    {
        var validation = ValidateCreate(dto);
        if (validation is not null)
            throw new ApiException(422, "The given data was invalid.", validation);

        var startTime = ParseIso(dto.StartTime!);
        var endTime = ParseIso(dto.EndTime!);

        var booking = await CreateWithLockAsync(
            dto.ResourceId!,
            dto.CustomerName!,
            dto.CustomerEmail!,
            startTime,
            endTime);

        await InvalidateAvailabilityCacheAsync(booking.ResourceId, booking.StartTime);

        // ایمیل تأیید fire-and-forget — خطای آن مانع پاسخ به کاربر نمی‌شود
        _mail.SendConfirmationInBackground(booking);

        return BookingResponse.From(booking);
    }

    private async Task<BookingEntity> CreateWithLockAsync(
        string resourceId,
        string customerName,
        string customerEmail,
        DateTimeOffset startTime,
        DateTimeOffset endTime)
    {
        const int maxAttempts = 3;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                // سطح ایزوله‌سازی SERIALIZABLE — معادل SET TRANSACTION ISOLATION LEVEL SERIALIZABLE
                await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

                var hasOverlap = await HasOverlappingBookingAsync(tx, resourceId, startTime, endTime);
                if (hasOverlap)
                    throw new BookingConflictException(resourceId);

                var expirationMinutes = _config.GetValue("BOOKING_EXPIRATION_MINUTES", 30);

                var booking = new BookingEntity
                {
                    ResourceId = resourceId,
                    CustomerName = customerName,
                    CustomerEmail = customerEmail,
                    StartTime = startTime,
                    EndTime = endTime,
                    Status = BookingStatus.Pending,
                    ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(expirationMinutes),
                };

                _db.Bookings.Add(booking);
                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                return booking;
            }
            catch (BookingConflictException)
            {
                throw;
            }
            catch (PostgresException ex) when (IsTransientConcurrencyError(ex))
            {
                if (attempt >= maxAttempts)
                    throw;

                _logger.LogWarning(
                    "تلاش مجدد تراکنش رزرو پس از خطای همزمانی ({SqlState})، تلاش {Attempt}",
                    ex.SqlState,
                    attempt);

                await Task.Delay(TimeSpan.FromMilliseconds(50 * attempt));
            }
        }
    }

    /// <summary>
    /// قفل ردیف‌های رزرو فعال (pending/confirmed) همان منبع که با بازه زمانی
    /// جدید هم‌پوشانی دارند — معادل lockForUpdate() در Eloquent.
    /// </summary>
    private async Task<bool> HasOverlappingBookingAsync(
        IDbContextTransaction tx,
        string resourceId,
        DateTimeOffset startTime,
        DateTimeOffset endTime)
    {
        var connection = _db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.Transaction = tx.GetDbTransaction();
        command.CommandText = """
            SELECT 1
            FROM bookings
            WHERE resource_id = @resourceId
              AND status IN ('pending', 'confirmed')
              AND start_time < @endTime
              AND end_time > @startTime
            FOR UPDATE
            """;

        command.Parameters.Add(new NpgsqlParameter("resourceId", NpgsqlDbType.Text) { Value = resourceId });
        command.Parameters.Add(new NpgsqlParameter("endTime", NpgsqlDbType.TimestampTz) { Value = endTime });
        command.Parameters.Add(new NpgsqlParameter("startTime", NpgsqlDbType.TimestampTz) { Value = startTime });

        // SELECT ... FOR UPDATE با توابع تجمیعی مجاز نیست؛ به همین دلیل به‌جای
        // COUNT از SELECT 1 و بررسی وجود ردیف استفاده می‌کنیم.
        var result = await command.ExecuteScalarAsync();
        return result is not null;
    }

    private static bool IsTransientConcurrencyError(PostgresException ex) =>
        ex.SqlState is PostgresErrorCodes.SerializationFailure
            or PostgresErrorCodes.DeadlockDetected;

    // ─────────────────────────────────────────────────────────────
    // GET /bookings (لیست + صفحه‌بندی + فیلتر)
    // ─────────────────────────────────────────────────────────────
    public async Task<BookingListResponse> ListAsync(ListBookingsQuery query)
    {
        var errors = ValidateList(query, out var page, out var limit, out var status);
        if (errors is not null)
            throw new ApiException(422, "The given data was invalid.", errors);

        var q = _db.Bookings.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.ResourceId))
            q = q.Where(b => b.ResourceId == query.ResourceId);

        if (status is not null)
        {
            var statusEnum = ParseStatus(status);
            q = q.Where(b => b.Status == statusEnum);
        }

        q = q.OrderByDescending(b => b.CreatedAt);

        var totalItems = await q.CountAsync();
        var rows = await q
            .Skip((page - 1) * limit)
            .Take(limit)
            .ToListAsync();

        return new BookingListResponse
        {
            Data = rows.Select(BookingResponse.From).ToList(),
            Meta = new BookingListMeta
            {
                Page = page,
                Limit = limit,
                TotalItems = totalItems,
                TotalPages = limit > 0 ? (int)Math.Ceiling(totalItems / (double)limit) : 0,
            },
        };
    }

    // ─────────────────────────────────────────────────────────────
    // GET /bookings/resources
    // ─────────────────────────────────────────────────────────────
    public async Task<List<string>> GetResourcesAsync()
    {
        return await _db.Bookings
            .AsNoTracking()
            .Select(b => b.ResourceId)
            .Distinct()
            .OrderBy(r => r)
            .ToListAsync();
    }

    // ─────────────────────────────────────────────────────────────
    // GET /bookings/availability/{resourceId}?date=YYYY-MM-DD
    // ─────────────────────────────────────────────────────────────
    public async Task<List<BookingResponse>> GetAvailabilityAsync(string resourceId, string? date)
    {
        var day = ParseAvailabilityDate(date);
        var dateKey = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var cacheKey = $"availability:{resourceId}:{dateKey}";

        var cached = await TryGetCachedAsync(cacheKey);
        if (cached is not null)
            return cached;

        var dayStart = new DateTimeOffset(day.Year, day.Month, day.Day, 0, 0, 0, TimeSpan.Zero);
        var dayEnd = dayStart.AddDays(1);

        var rows = await _db.Bookings
            .AsNoTracking()
            .Where(b => b.ResourceId == resourceId)
            .Where(b => b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed)
            .Where(b => b.StartTime < dayEnd && b.EndTime > dayStart)
            .OrderBy(b => b.StartTime)
            .ToListAsync();

        var result = rows.Select(BookingResponse.From).ToList();

        var ttlSeconds = _config.GetValue("REDIS_TTL", 60);
        await TrySetCachedAsync(cacheKey, result, ttlSeconds);

        return result;
    }

    // ─────────────────────────────────────────────────────────────
    // GET /bookings/{id}
    // ─────────────────────────────────────────────────────────────
    public async Task<BookingResponse> FindOneAsync(string id)
    {
        var booking = await FindBookingAsync(id);
        return BookingResponse.From(booking);
    }

    // ─────────────────────────────────────────────────────────────
    // PATCH /bookings/{id}/confirm
    // ─────────────────────────────────────────────────────────────
    public async Task<BookingResponse> ConfirmAsync(string id)
    {
        var booking = await _db.Bookings.FirstOrDefaultAsync(b => b.Id == ParseId(id))
            ?? throw new ApiException(404, $"رزروی با شناسه {id} یافت نشد");

        if (booking.Status != BookingStatus.Pending)
            throw new BookingConflictException(booking.ResourceId);

        if (booking.ExpiresAt is not null && booking.ExpiresAt < DateTimeOffset.UtcNow)
        {
            booking.Status = BookingStatus.Expired;
            await _db.SaveChangesAsync();

            throw new ApiException(404, "مهلت این رزرو به پایان رسیده است. لطفاً دوباره رزرو کنید.");
        }

        booking.Status = BookingStatus.Confirmed;
        booking.ExpiresAt = null;
        await _db.SaveChangesAsync();

        return BookingResponse.From(booking);
    }

    // ─────────────────────────────────────────────────────────────
    // PATCH /bookings/{id}/cancel
    // ─────────────────────────────────────────────────────────────
    public async Task<BookingResponse> CancelAsync(string id)
    {
        var booking = await _db.Bookings.FirstOrDefaultAsync(b => b.Id == ParseId(id))
            ?? throw new ApiException(404, $"رزروی با شناسه {id} یافت نشد");

        booking.Status = BookingStatus.Cancelled;
        await _db.SaveChangesAsync();

        await InvalidateAvailabilityCacheAsync(booking.ResourceId, booking.StartTime);

        return BookingResponse.From(booking);
    }

    // ─────────────────────────────────────────────────────────────
    // منقضی‌سازی رزروهای PENDING (توسط background service هر ۵ دقیقه)
    // ─────────────────────────────────────────────────────────────
    public async Task<int> ExpireOverdueBookingsAsync()
    {
        var now = DateTimeOffset.UtcNow;

        return await _db.Bookings
            .Where(b => b.Status == BookingStatus.Pending)
            .Where(b => b.ExpiresAt != null && b.ExpiresAt < now)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BookingStatus.Expired));
    }

    // ─────────────────────────────────────────────────────────────
    // کمکی‌ها
    // ─────────────────────────────────────────────────────────────
    private async Task<BookingEntity> FindBookingAsync(string id)
    {
        var guid = ParseId(id);
        return await _db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == guid)
            ?? throw new ApiException(404, $"رزروی با شناسه {id} یافت نشد");
    }

    private static Guid ParseId(string id)
    {
        return Guid.TryParse(id, out var guid)
            ? guid
            : Guid.Empty;
    }

    private static DateTimeOffset ParseIso(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);

    private static BookingStatus ParseStatus(string status) => status switch
    {
        "pending" => BookingStatus.Pending,
        "confirmed" => BookingStatus.Confirmed,
        "cancelled" => BookingStatus.Cancelled,
        "expired" => BookingStatus.Expired,
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    private static Dictionary<string, string[]>? ValidateCreate(CreateBookingRequest dto)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(dto.ResourceId))
            errors["resourceId"] = new[] { "شناسه منبع (resourceId) الزامی است" };

        if (string.IsNullOrWhiteSpace(dto.CustomerName))
            errors["customerName"] = new[] { "نام مشتری الزامی است" };

        if (string.IsNullOrWhiteSpace(dto.CustomerEmail) || !IsValidEmail(dto.CustomerEmail))
            errors["customerEmail"] = new[] { "ایمیل معتبر وارد کنید" };

        if (!IsValidIso(dto.StartTime))
            errors["startTime"] = new[] { "startTime باید یک تاریخ معتبر ISO باشد" };

        if (!IsValidIso(dto.EndTime))
            errors["endTime"] = new[] { "endTime باید یک تاریخ معتبر ISO باشد" };

        if (errors.Count == 0)
        {
            var start = ParseIso(dto.StartTime!);
            var end = ParseIso(dto.EndTime!);

            // معادل @Validate(IsEndAfterStartConstraint)
            if (end <= start)
                errors["endTime"] = new[] { "زمان پایان (endTime) باید بعد از زمان شروع (startTime) باشد" };
        }

        return errors.Count == 0 ? null : errors;
    }

    private static Dictionary<string, string[]>? ValidateList(
        ListBookingsQuery query,
        out int page,
        out int limit,
        out string? status)
    {
        page = 1;
        limit = 10;
        status = null;

        var errors = new Dictionary<string, string[]>();

        if (!string.IsNullOrWhiteSpace(query.Page))
        {
            if (!int.TryParse(query.Page, out page))
                errors["page"] = new[] { "page باید عدد صحیح باشد" };
            else if (page < 1)
                errors["page"] = new[] { "page باید حداقل ۱ باشد" };
        }

        if (!string.IsNullOrWhiteSpace(query.Limit))
        {
            if (!int.TryParse(query.Limit, out limit))
                errors["limit"] = new[] { "limit باید عدد صحیح باشد" };
            else if (limit < 1)
                errors["limit"] = new[] { "limit باید حداقل ۱ باشد" };
            else if (limit > 100)
                errors["limit"] = new[] { "limit نمی‌تواند بیشتر از ۱۰۰ باشد" };
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            status = query.Status.ToLowerInvariant();
            if (status is not ("pending" or "confirmed" or "cancelled" or "expired"))
                errors["status"] = new[] { "status نامعتبر است" };
        }

        return errors.Count == 0 ? null : errors;
    }

    private static bool IsValidIso(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
            && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _);
    }

    private static bool IsValidEmail(string email)
    {
        try
        {
            return MailAddress.TryCreate(email, out _);
        }
        catch
        {
            return false;
        }
    }

    private static DateTime ParseAvailabilityDate(string? date)
    {
        if (!string.IsNullOrWhiteSpace(date)
            && DateTime.TryParse(
                date,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed))
        {
            return parsed.Date;
        }

        return DateTime.UtcNow.Date;
    }

    private static string AvailabilityCacheKey(string resourceId, DateTimeOffset startTime) =>
        $"availability:{resourceId}:{startTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    private async Task InvalidateAvailabilityCacheAsync(string resourceId, DateTimeOffset startTime)
    {
        try
        {
            await _cache.RemoveAsync(AvailabilityCacheKey(resourceId, startTime));
        }
        catch (Exception ex)
        {
            _logger.LogWarning("حذف از کش Redis ناموفق بود: {Message}", ex.Message);
        }
    }

    private async Task<List<BookingResponse>?> TryGetCachedAsync(string key)
    {
        try
        {
            var bytes = await _cache.GetAsync(key);
            return bytes is null ? null : JsonSerializer.Deserialize<List<BookingResponse>>(bytes);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("خواندن از کش ناموفق بود: {Message}", ex.Message);
            return null;
        }
    }

    private async Task TrySetCachedAsync(string key, List<BookingResponse> value, int ttlSeconds)
    {
        try
        {
            await _cache.SetAsync(
                key,
                JsonSerializer.SerializeToUtf8Bytes(value),
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(ttlSeconds),
                });
        }
        catch (Exception ex)
        {
            _logger.LogWarning("نوشتن در کش ناموفق بود: {Message}", ex.Message);
        }
    }
}
