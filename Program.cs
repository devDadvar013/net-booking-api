using System.Text.Encodings.Web;
using System.Text.Json;
using Booking.Api.Data;
using Booking.Api.Dtos;
using Booking.Api.Infrastructure;
using Booking.Api.Models;
using Booking.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

// ─────────────────────────────────────────────────────────────
// ۰) بارگذاری فایل‌های .env و .env.production (اگر وجود داشته باشند).
//    متغیرهایی که از قبل در محیط هستند (مثل PORT در Render) اولویت دارند.
// ─────────────────────────────────────────────────────────────
LoadEnvFile(".env");
LoadEnvFile(".env.production");

// نکته: در کانتینرهای Render محدودیت inotify (۱۲۸) وجود دارد؛ برای همین در Dockerfile
// متغیر DOTNET_hostBuilder__reloadConfigOnChange=false ست شده تا FileSystemWatcher
// پیش‌فرض appsettings.json ساخته نشود (خطای "inotify instances" در دیپلوی).
var builder = WebApplication.CreateBuilder(args);

// ─────────────────────────────────────────────────────────────
// ۱) اتصال PostgreSQL — اول DB_URL، بعد ConnectionStrings:Default
//    (معادل DB_URL در نسخه Laravel / NestJS اصلی)
// ─────────────────────────────────────────────────────────────
var connectionString = Environment.GetEnvironmentVariable("DB_URL")
    ?? builder.Configuration.GetConnectionString("Default");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "اتصال دیتابیس تعریف نشده است. متغیر محیطی DB_URL را بگذارید یا " +
        "ConnectionStrings:Default را در appsettings.Development.json تنظیم کنید.");
}

// نگاشت CLR enum به PostgreSQL enum (bookings_status_enum) — لازمه EF Core 8/Npgsql 8
var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
dataSourceBuilder.MapEnum<BookingStatus>("bookings_status_enum");
var dataSource = dataSourceBuilder.Build();
builder.Services.AddSingleton(dataSource);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql().UseSnakeCaseNamingConvention());

// ─────────────────────────────────────────────────────────────
// ۲) کش دسترسی‌پذیری — Redis اگر پیکربندی شده باشد، در غیر این صورت حافظه.
//    (معادل Cache facade با درایور redis در Laravel)
// ─────────────────────────────────────────────────────────────
var redisUrl = Environment.GetEnvironmentVariable("REDIS_URL");
var redisHost = Environment.GetEnvironmentVariable("REDIS_HOST");
var redisPort = Environment.GetEnvironmentVariable("REDIS_PORT") ?? "6379";

if (!string.IsNullOrWhiteSpace(redisUrl))
{
    // REDIS_URL می‌تواند هم فرمت StackExchange.Redis باشد (host:port,password=...) و هم
    // آدرس redis:// یا rediss:// (مثل خروجی Render/Upstash/Redis Cloud) — هر دو پشتیبانی می‌شود
    builder.Services.AddStackExchangeRedisCache(o => o.Configuration = ToStackExchangeConfig(redisUrl));
}
else if (!string.IsNullOrWhiteSpace(redisHost))
{
    builder.Services.AddStackExchangeRedisCache(o => o.Configuration = $"{redisHost}:{redisPort}");
}
else
{
    // حالت بدون Redis: کش درون‌حافظه‌ای (تک‌پراسسی) — برنامه بدون Redis هم کار می‌کند
    builder.Services.AddDistributedMemoryCache();
}

// ─────────────────────────────────────────────────────────────
// ۳) سرویس‌ها
// ─────────────────────────────────────────────────────────────
builder.Services.AddScoped<BookingService>();
builder.Services.AddScoped<BookingEmailService>();
builder.Services.AddScoped<SetupService>();
builder.Services.AddHostedService<ExpireBookingsBackgroundService>();

// ─────────────────────────────────────────────────────────────
// ۴) کنترلرها + JSON camelCase + خطاهای اعتبارسنجی به قالب Laravel (422)
// ─────────────────────────────────────────────────────────────
builder.Services
    .AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        // معادل قالب خطای اعتبارسنجی Laravel:
        // { message: "The given data was invalid.", errors: { field: [...] } }
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(kv => kv.Value?.Errors.Count > 0)
                .ToDictionary(
                    kv => JsonNamingPolicy.CamelCase.ConvertName(kv.Key),
                    kv => kv.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

            return new ObjectResult(new ErrorEnvelope
            {
                Message = "The given data was invalid.",
                Errors = errors,
            })
            {
                StatusCode = StatusCodes.Status422UnprocessableEntity,
            };
        };
    })
    .AddJsonOptions(options =>
    {
        // فرانت‌اند (Angular) انتظار camelCase دارد: resourceId, customerName, startTime, ...
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
        options.JsonSerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
    });

// ─────────────────────────────────────────────────────────────
// ۵) CORS (مانند cors: true در NestJS)
// ─────────────────────────────────────────────────────────────
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

app.UseCors();
app.UseMiddleware<ExceptionHandlingMiddleware>();

// Health check برای Render و سایر ارکستراتورها
// (بدون این مسیر، health check پیش‌فرض روی / با 404 پاسخ می‌دهد و instance ناسالم شناخته می‌شود)
app.MapGet("/", () => Results.Ok(new { status = "ok", service = "Booking.Api", health = "/healthz" }));
app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));

app.MapControllers();

app.Run();

/// <summary>
/// خواندن فایل .env / .env.production و قرار دادن مقادیر در محیط برنامه.
/// مقادیر موجود در محیط (که Render یا سیستم تزریق کرده) بازنویسی نمی‌شوند.
/// </summary>
static void LoadEnvFile(string path)
{
    if (!File.Exists(path)) return;

    foreach (var rawLine in File.ReadAllLines(path))
    {
        var line = rawLine.Trim();
        if (line.Length == 0 || line.StartsWith('#')) continue;

        var eq = line.IndexOf('=');
        if (eq <= 0) continue;

        var key = line[..eq].Trim();
        var value = line[(eq + 1)..].Trim().Trim('"');
        if (key.Length == 0) continue;

        if (Environment.GetEnvironmentVariable(key) is not null) continue;
        Environment.SetEnvironmentVariable(key, value);
    }
}

/// <summary>
/// تبدیل آدرس redis:// یا rediss:// به فرمت اتصال StackExchange.Redis:
///   rediss://default:pass@myhost:6379  →  myhost:6379,user=default,password=pass,ssl=true
/// ورودی‌های غیر از این فرمت (مثل فرمت آماده‌ی StackExchange) بدون تغییر برمی‌گردند.
/// </summary>
static string ToStackExchangeConfig(string redisUrl)
{
    if (!Uri.TryCreate(redisUrl, UriKind.Absolute, out var uri) ||
        uri.Scheme is not ("redis" or "rediss"))
    {
        return redisUrl;
    }

    var parts = new List<string>
    {
        $"{uri.Host}:{(uri.IsDefaultPort ? (uri.Scheme == "rediss" ? 6380 : 6379) : uri.Port)}",
    };

    if (!string.IsNullOrEmpty(uri.UserInfo))
    {
        var userInfo = Uri.UnescapeDataString(uri.UserInfo);
        var colon = userInfo.IndexOf(':');
        var user = colon >= 0 ? userInfo[..colon] : userInfo;
        var password = colon >= 0 ? userInfo[(colon + 1)..] : string.Empty;

        if (!string.IsNullOrEmpty(user)) parts.Add($"user={user}");
        if (!string.IsNullOrEmpty(password)) parts.Add($"password={password}");
    }

    if (uri.Scheme == "rediss") parts.Add("ssl=true");

    if (!string.IsNullOrEmpty(uri.AbsolutePath) && uri.AbsolutePath != "/" &&
        int.TryParse(uri.AbsolutePath.Trim('/'), out var database))
    {
        parts.Add($"defaultDatabase={database}");
    }

    return string.Join(",", parts);
}
