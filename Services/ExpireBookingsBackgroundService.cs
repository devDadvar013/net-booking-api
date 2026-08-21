namespace Booking.Api.Services;

/// <summary>
/// منقضی‌سازی خودکار رزروهای PENDING — معادل @Cron(EVERY_5_MINUTES)
/// در tasks/cleanup.service.ts و Schedule::command()->everyFiveMinutes() در Laravel.
/// </summary>
public class ExpireBookingsBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ExpireBookingsBackgroundService> _logger;

    public ExpireBookingsBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<ExpireBookingsBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<BookingService>();
                var count = await service.ExpireOverdueBookingsAsync();

                if (count > 0)
                {
                    _logger.LogInformation("بررسی رزروهای منقضی‌شده: {Count} رزرو منقضی شد.", count);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطا در پاک‌سازی رزروهای منقضی‌شده: {Message}", ex.Message);
            }
        }
    }
}
