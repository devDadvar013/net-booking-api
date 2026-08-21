using System.Net;
using System.Net.Mail;
using BookingEntity = Booking.Api.Models.Booking;

namespace Booking.Api.Services;

/// <summary>
/// ارسال ایمیل تأیید به‌صورت fire-and-forget — معادل Mail::queue + .catch()
/// بدون await در نسخه NestJS/Laravel. خطای ارسال هیچ‌وقت پاسخ API را خراب نمی‌کند.
/// </summary>
public class BookingEmailService
{
    private readonly IConfiguration _config;
    private readonly ILogger<BookingEmailService> _logger;

    public BookingEmailService(IConfiguration config, ILogger<BookingEmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public void SendConfirmationInBackground(BookingEntity booking)
    {
        var host = _config["MAIL_HOST"];
        if (string.IsNullOrWhiteSpace(host))
        {
            _logger.LogInformation(
                "SMTP پیکربندی نشده است؛ ایمیل تأیید رزرو {Id} ارسال نشد.",
                booking.Id);
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await SendAsync(booking);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطا در ارسال ایمیل تأیید: {Message}", ex.Message);
            }
        });
    }

#pragma warning disable SYSLIB0014 // SmtpClient — برای ارسال ساده SMTP کافی است
    private async Task SendAsync(BookingEntity booking)
    {
        using var message = new MailMessage
        {
            From = new MailAddress(
                _config["MAIL_FROM_ADDRESS"] ?? "no-reply@booking.com",
                _config["MAIL_FROM_NAME"] ?? "Booking System"),
            Subject = "تأیید رزرو شما",
            IsBodyHtml = true,
            Body = BuildHtml(booking),
        };
        message.To.Add(booking.CustomerEmail);

        using var client = new SmtpClient
        {
            Host = _config["MAIL_HOST"]!,
            Port = _config.GetValue("MAIL_PORT", 587),
            EnableSsl = (_config["MAIL_ENCRYPTION"] ?? "tls").Equals("tls", StringComparison.OrdinalIgnoreCase),
            Credentials = new NetworkCredential(
                _config["MAIL_USERNAME"] ?? string.Empty,
                _config["MAIL_PASSWORD"] ?? string.Empty),
        };

        await client.SendMailAsync(message);
    }
#pragma warning restore SYSLIB0014

    private static string BuildHtml(BookingEntity booking)
    {
        var status = booking.Status.ToString().ToLowerInvariant();
        return $"""
            <div style="font-family: Tahoma, sans-serif; direction: rtl; text-align: right;">
                <h2>رزرو شما با موفقیت ثبت شد</h2>
                <p>سلام {booking.CustomerName} عزیز،</p>
                <p>رزرو شما با جزئیات زیر ثبت گردید:</p>
                <ul>
                    <li>کد رزرو: {booking.Id}</li>
                    <li>شروع: {booking.StartTime:yyyy-MM-dd HH:mm}</li>
                    <li>پایان: {booking.EndTime:yyyy-MM-dd HH:mm}</li>
                    <li>وضعیت: {status}</li>
                </ul>
                <p>با تشکر از اعتماد شما.</p>
            </div>
            """;
    }
}
