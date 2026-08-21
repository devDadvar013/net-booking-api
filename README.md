# سیستم رزرواسیون آنلاین — نسخه ASP.NET Core 8 + PostgreSQL + Redis

بازنویسی کامل سیستم رزرو (نسخه‌های NestJS و Laravel) با **ASP.NET Core 8 (.NET 8)**.
تمام منطق تجاری نسخه‌ی اصلی دقیقاً حفظ شده است:

- جلوگیری از تداخل زمانی با تراکنش `SERIALIZABLE` + قفل ردیف (`SELECT ... FOR UPDATE`)
- کش availability در Redis
- ارسال ایمیل تأیید fire-and-forget
- منقضی‌سازی خودکار رزروهای `pending` هر ۵ دقیقه

> **نکته درباره نام «ASP.NET Framework»:** روی این سیستم فقط SDK دات‌نت 8 نصب است
> (کلاسیک .NET Framework 4.x نیاز به IIS + Visual Studio/MSBuild دارد و در دسترس نیست)،
> و پروژه‌های قبلی این پوشه (`ShopCrm.Api` و `CalorieCounter.Api`) همگی روی `net8.0` هستند.
> بنابراین این نسخه هم با همان قراردادها و روی ASP.NET Core 8 ساخته شده است.

---

## دیتابیس‌ها

| سرویس | نوع | تنظیم پیش‌فرض محلی |
|---|---|---|
| PostgreSQL | پایگاه داده اصلی (`booking_db`، جدول `bookings` + enum `bookings_status_enum`) | `Host=127.0.0.1;Port=5432;Database=booking_db;Username=postgres;Password=123456` |
| Redis | کش دسترسی‌پذیری (TTL پیش‌فرض ۶۰ ثانیه) | `127.0.0.1:6379` (بدون پسورد) |

برنامه به همان دیتابیس `booking_db` موجود وصل می‌شود؛ یعنی با نسخه‌ی Laravel/NestJS
هم‌سازگار است و جدول جدیدی نمی‌سازد.

## پیش‌نیازها

- .NET SDK 8 (روی این سیستم: `C:\Users\Mr_Mahdi\.dotnet\dotnet.exe`)
- PostgreSQL (جدول و enum از قبل وجود دارند)
- Redis (اختیاری — اگر نبود، کش درون‌حافظه‌ای استفاده می‌شود)

## اجرا

```bash
cd C:\xampp\htdocs\shop-order-system\.net\Booking.Api
dotnet build
ASPNETCORE_ENVIRONMENT=Development \
REDIS_HOST=127.0.0.1 \
REDIS_PORT=6379 \
dotnet run
```

سرور روی `http://localhost:8000` بالا می‌آید (همان پورت `php artisan serve`).

### متغیرهای محیطی

| متغیر | توضیح | پیش‌فرض |
|---|---|---|
| `DB_URL` | connection string کامل PostgreSQL (اولویت بالاتر از `ConnectionStrings:Default`) | — |
| `REDIS_URL` | آدرس کامل Redis (مثلاً `rediss://...`) | — |
| `REDIS_HOST` / `REDIS_PORT` | آدرس Redis محلی | — / `6379` |
| `REDIS_TTL` | مدت کش availability (ثانیه) | `60` |
| `BOOKING_EXPIRATION_MINUTES` | مهلت تأیید رزرو pending | `30` |
| `MAIL_HOST` / `MAIL_PORT` / `MAIL_USERNAME` / `MAIL_PASSWORD` | SMTP ایمیل تأیید | خالی (ایمیل غیرفعال) |
| `SETUP_ENABLED` | فعال بودن مسیر `/setup` | `true` |
| `ALLOW_DESTRUCTIVE_SETUP` | اجازه `?fresh=1` در production | `false` |

### راه‌اندازی دیتابیس از طریق URL

```
GET  /setup            ← ساخت enum + جدول (در صورت نبود) + seed
GET  /setup?fresh=1    ← drop و ساخت از نو + seed
POST /setup            ← همان رفتار GET
```

## مستندات API

| متد | مسیر | توضیح |
|---|---|---|
| `POST` | `/bookings` | ایجاد رزرو جدید (وضعیت اولیه: `pending`) |
| `GET` | `/bookings?page=&limit=&resourceId=&status=` | لیست رزروها با صفحه‌بندی و فیلتر |
| `GET` | `/bookings/resources` | لیست یکتای شناسه‌ی منابع رزرو شده |
| `GET` | `/bookings/availability/{resourceId}?date=YYYY-MM-DD` | رزروهای فعال آن منبع در آن روز (کش‌شده) |
| `GET` | `/bookings/{id}` | جزئیات یک رزرو |
| `PATCH` | `/bookings/{id}/confirm` | تأیید نهایی رزرو `pending` |
| `PATCH` | `/bookings/{id}/cancel` | لغو رزرو |

### نمونه درخواست

```bash
curl -X POST http://localhost:8000/bookings \
  -H "Content-Type: application/json" \
  -d '{
    "resourceId": "room-1",
    "customerName": "Ali Rezaei",
    "customerEmail": "ali@example.com",
    "startTime": "2026-08-01T10:00:00Z",
    "endTime": "2026-08-01T11:00:00Z"
  }'
```

در صورت تداخل زمانی → `409 Conflict` با پیام فارسی. خطاهای اعتبارسنجی → `422` با قالب
`{ message, errors }` (دقیقاً مثل Laravel).

## ساختار پروژه

```
Booking.Api/
  Controllers/
    BookingsController.cs      # مسیرهای /bookings
    SetupController.cs         # مسیر /setup
  Data/AppDbContext.cs         # نگاشت جدول bookings + enum + timestamps
  Dtos/                        # DTOهای ورودی/خروجی (camelCase)
  Exceptions/                  # ApiException + BookingConflictException
  Infrastructure/
    ExceptionHandlingMiddleware.cs
  Models/
    Booking.cs
    BookingStatus.cs           # enum با [PgName] برای PostgreSQL enum
  Services/
    BookingService.cs          # منطق اصلی (SERIALIZABLE + FOR UPDATE + کش)
    BookingEmailService.cs     # ایمیل fire-and-forget
    ExpireBookingsBackgroundService.cs  # انقضای هر ۵ دقیقه
    SetupService.cs            # migration + seed
  Program.cs
```

---

## استقرار (Deployment) روی Render

فایل‌های لازم برای دیپلوی به این ریپو اضافه شده است:

| فایل | کاربرد |
|---|---|
| `Dockerfile` | ایمج چندمرحله‌ای .NET 8 — روی `$PORT` گوش می‌دهد (پیش‌فرض محلی `8080`) |
| `docker-compose.yml` | اجرای محلی کامل (API + PostgreSQL + Redis) با `docker compose up --build` |
| `render.yaml` | Blueprint Render: ساخت Web Service + PostgreSQL + Redis و اتصال خودکار envها |

### روش ۱ — Blueprint (پیشنهادی)

1. ریپو را به GitHub پوش کنید.
2. در [dashboard.render.com](https://dashboard.render.com) → **New → Blueprint** → ریپو را انتخاب کنید.
3. در `render.yaml` مقدار `repo` را با آدرس ریپوی خودتان عوض کنید.
4. بعد از دیپلوی، یک بار `GET https://<your-app>.onrender.com/setup` بزنید تا جدول `bookings` و enum ساخته و seed شود.

### روش ۲ — دستی در داشبورد

1. **Web Service** جدید با runtime دلخواه (Docker یا .NET 8) بسازید؛ Dockerfile از قبل هست.
2. **PostgreSQL** جدید بسازید و خروجی اتصال را کپی کنید.
3. **Redis** جدید بسازید و اتصال `rediss://...` را کپی کنید.
4. در Web Service این متغیرهای محیطی را بگذارید:

   | متغیر | مقدار |
   |---|---|
   | `ASPNETCORE_ENVIRONMENT` | `Production` |
   | `DB_URL` | connection string کامل PostgreSQL (فرمت `Host=...;` یا `postgres://...` هر دو پشتیبانی می‌شود) |
   | `REDIS_URL` | آدرس کامل Redis (مثلاً `rediss://default:...@host:6379`) — اختیاری |
   | `MAIL_HOST`, `MAIL_PORT`, `MAIL_USERNAME`, `MAIL_PASSWORD`, `MAIL_FROM_ADDRESS`, `MAIL_FROM_NAME` | SMTP — اختیاری |

5. Health Check Path را روی `/healthz` بگذارید (پیش‌فرض `/` جواب 404 می‌دهد).
6. پورت: اپلیکیشن به صورت خودکار روی متغیر `PORT` که Render تزریق می‌کند گوش می‌دهد؛ کاری لازم نیست.
7. بعد از بالا آمدن، `GET /setup` را یک بار صدا بزنید. برای ریست کامل دیتابیس: `GET /setup?fresh=1` (فقط با `ALLOW_DESTRUCTIVE_SETUP=true` در production).

> نکته: Redis اختیاری است؛ اگر تعریف نشود برنامه با کش درون‌حافظه‌ای بالا می‌آید.
> نکته: در پلن رایگان Render سرویس‌ها بعد از مدتی بی‌استفاده خواب می‌روند و اولین درخواست کندتر است.
