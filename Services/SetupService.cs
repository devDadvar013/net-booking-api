using Booking.Api.Data;
using Booking.Api.Dtos;
using Booking.Api.Models;
using Microsoft.EntityFrameworkCore;
using BookingEntity = Booking.Api.Models.Booking;

namespace Booking.Api.Services;

/// <summary>
/// معادل SetupController + migration + seeder در Laravel:
/// ساخت enum/جدول bookings (در صورت نبود) و seed داده نمونه.
/// </summary>
public class SetupService
{
    private readonly AppDbContext _db;
    private readonly ILogger<SetupService> _logger;

    public SetupService(AppDbContext db, ILogger<SetupService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<SetupResult> RunAsync(bool fresh, bool seed = true, CancellationToken ct = default)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var output = new List<string>();

        if (fresh)
        {
            await _db.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS bookings;", ct);
            await _db.Database.ExecuteSqlRawAsync("DROP TYPE IF EXISTS bookings_status_enum;", ct);
            output.Add("جدول bookings و enum حذف شدند (fresh).");
        }

        // ساخت enum وضعیت (اگر وجود نداشته باشد)
        await _db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_type WHERE typname = 'bookings_status_enum') THEN
                    CREATE TYPE bookings_status_enum AS ENUM ('pending', 'confirmed', 'cancelled', 'expired');
                END IF;
            END
            $$;
            """,
            ct);

        // ساخت جدول — دقیقاً مطابق schema جدول موجود (ساخته‌شده توسط TypeORM)
        await _db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS bookings (
                id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                resource_id varchar NOT NULL,
                customer_name varchar NOT NULL,
                customer_email varchar NOT NULL,
                start_time timestamptz NOT NULL,
                end_time timestamptz NOT NULL,
                status bookings_status_enum NOT NULL DEFAULT 'pending',
                expires_at timestamptz NULL,
                created_at timestamp without time zone NOT NULL DEFAULT now(),
                updated_at timestamp without time zone NOT NULL DEFAULT now()
            );
            """,
            ct);

        output.Add("migration اجرا شد (enum bookings_status_enum + جدول bookings).");

        // ایندکس تداخل زمانی — فقط اگر ایندکسی روی همین سه ستون وجود نداشته باشد
        await _db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_indexes
                    WHERE schemaname = 'public'
                      AND tablename = 'bookings'
                      AND indexdef LIKE '%(resource_id, start_time, end_time)%'
                ) THEN
                    CREATE INDEX bookings_resource_id_start_time_end_time_idx
                    ON bookings (resource_id, start_time, end_time);
                END IF;
            END
            $$;
            """,
            ct);

        if (seed && !await _db.Bookings.AnyAsync(ct))
        {
            await SeedAsync(ct);
            output.Add("seed اجرا شد (داده نمونه).");
        }
        else if (seed)
        {
            output.Add("دیتابیس از قبل داده دارد — seed اجرا نشد.");
        }

        var duration = Math.Round((DateTimeOffset.UtcNow - startedAt).TotalSeconds, 2);
        var mode = fresh ? "migrate:fresh --seed" : "migrate --seed";

        _logger.LogInformation("Setup کامل شد: mode={Mode} duration={Duration}s", mode, duration);

        return new SetupResult
        {
            Ok = true,
            ExitCode = 0,
            Mode = mode,
            DurationSeconds = duration,
            Output = string.Join('\n', output),
        };
    }

    private async Task SeedAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var list = new List<BookingEntity>();

        void Add(
            string resourceId,
            string name,
            string email,
            int daysOffset,
            int hour,
            int durationHours,
            BookingStatus status,
            bool pendingExpiry = false)
        {
            var start = new DateTimeOffset(now.Year, now.Month, now.Day, hour, 0, 0, TimeSpan.Zero)
                .AddDays(daysOffset);

            list.Add(new BookingEntity
            {
                ResourceId = resourceId,
                CustomerName = name,
                CustomerEmail = email,
                StartTime = start,
                EndTime = start.AddHours(durationHours),
                Status = status,
                ExpiresAt = pendingExpiry
                    ? now.AddMinutes(30)
                    : status == BookingStatus.Expired
                        ? start.AddMinutes(-5)
                        : null,
            });
        }

        // CONFIRMED — ۵ روز آینده
        Add("room-1", "علی رضایی", "ali.rezaei@example.com", 1, 10, 1, BookingStatus.Confirmed);
        Add("room-2", "مریم کریمی", "maryam.karimi@example.com", 2, 14, 2, BookingStatus.Confirmed);
        Add("room-3", "حسین مرادی", "hossein.moradi@example.com", 3, 9, 1, BookingStatus.Confirmed);
        Add("room-1", "زهرا صادقی", "zahra.sadeghi@example.com", 4, 16, 3, BookingStatus.Confirmed);

        // PENDING — امروز/فردا (۳۰ دقیقه فرصت تأیید)
        Add("room-2", "رضا قاسمی", "reza.ghasemi@example.com", 0, 18, 1, BookingStatus.Pending, pendingExpiry: true);
        Add("room-1", "نگار احمدی", "negar.ahmadi@example.com", 1, 12, 2, BookingStatus.Pending, pendingExpiry: true);

        // CANCELLED
        Add("room-3", "مهدی نیک‌نام", "mahdi.niknam@example.com", 5, 11, 1, BookingStatus.Cancelled);
        Add("room-2", "سارا موسوی", "sara.mousavi@example.com", 6, 15, 2, BookingStatus.Cancelled);

        // EXPIRED — گذشته
        Add("room-1", "امیر حسینی", "amir.hosseini@example.com", -2, 10, 1, BookingStatus.Expired);

        _db.Bookings.AddRange(list);
        await _db.SaveChangesAsync(ct);
    }
}
