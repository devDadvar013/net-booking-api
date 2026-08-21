using Booking.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using BookingEntity = Booking.Api.Models.Booking;

namespace Booking.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<BookingEntity> Bookings => Set<BookingEntity>();

    /// <summary>
    /// جدول Laravel/TypeORM ستون‌های created_at/updated_at را به‌صورت
    /// timestamp without time zone نگه می‌دارد. در کل برنامه از DateTimeOffset
    /// (UTC) استفاده می‌کنیم؛ این converter در مرز EF آن را به DateTime
    /// بدون Kind تبدیل می‌کند (دقیقاً همان الگوی ShopCrm.Api).
    /// </summary>
    private static readonly ValueConverter<DateTimeOffset, DateTime> UtcDateTimeConverter = new(
        v => DateTime.SpecifyKind(v.UtcDateTime, DateTimeKind.Unspecified),
        v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.HasPostgresEnum<BookingStatus>("bookings_status_enum");

        mb.Entity<BookingEntity>(e =>
        {
            e.ToTable("bookings");

            e.Property(b => b.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            e.Property(b => b.Status)
                .HasColumnType("bookings_status_enum");

            // ستون‌های timestamptz
            e.Property(b => b.StartTime).HasColumnType("timestamp with time zone");
            e.Property(b => b.EndTime).HasColumnType("timestamp with time zone");
            e.Property(b => b.ExpiresAt).HasColumnType("timestamp with time zone");

            // ستون‌های timestamp without time zone (مطابق جدول موجود)
            e.Property(b => b.CreatedAt)
                .HasConversion(UtcDateTimeConverter)
                .HasColumnType("timestamp without time zone");
            e.Property(b => b.UpdatedAt)
                .HasConversion(UtcDateTimeConverter)
                .HasColumnType("timestamp without time zone");

            // ایندکس برای کوئری تداخل زمانی — معادل @Index(['resourceId','startTime','endTime'])
            e.HasIndex(b => new { b.ResourceId, b.StartTime, b.EndTime });
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var entry in ChangeTracker.Entries<BookingEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    if (entry.Entity.Id == Guid.Empty)
                        entry.Entity.Id = Guid.NewGuid();
                    if (entry.Entity.CreatedAt == default)
                        entry.Entity.CreatedAt = now;
                    if (entry.Entity.UpdatedAt == default)
                        entry.Entity.UpdatedAt = now;
                    break;

                case EntityState.Modified:
                    entry.Entity.UpdatedAt = now;
                    break;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
