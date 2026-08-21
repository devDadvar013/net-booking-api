# راهنمای دیپلوی روی Render — همه چیزهایی که باید بنویسی

این فایل همهی آدرسها و مقادیری را که باید خودت کپی/نوشته کنی لیست میکند.
هر مورد را که انجام دادی تیک بزن. (این فایل فقط راهنماست — نیازی به کامیت شدن ندارد.)

---

## ۱) فایلهای پروژه (همه آماده است ✅)

- [ ] `Dockerfile` ✅ موجود
- [ ] `.dockerignore` ✅ موجود
- [ ] `docker-compose.yml` ✅ موجود (فقط برای تست محلی)
- [ ] `render.yaml` ✅ موجود — **یک تغییر لازم دارد (مورد زیر)**

| کجا | چه بنویسی | نمونه | مقدار تو |
|---|---|---|---|
| `render.yaml` → خط `repo:` | آدرس ریپوی گیتهاب خودت | `https://github.com/ali/booking-api` | `____________________` |

---

## ۲) گیت و گیتهاب (چون این پوشه هنوز git نیست)

```bash
git init
git add -A
git commit -m "init"
```
سپس یک ریپوی خالی در GitHub بساز و push کن:

```bash
git remote add origin https://github.com/<username>/<repo>.git
git branch -M main
git push -u origin main
```

- [ ] ریپو روی GitHub آمد

---

## ۳) ساخت سرویسها در Render

**روش A — Blueprint (پیشنهادی):** dashboard.render.com → New → Blueprint → ریپو را انتخاب کن.
Render خودش Web Service + PostgreSQL + Redis را میسازد و `DB_URL` و `REDIS_URL` را خودکار وصل میکند
(قدمهای ۴ و ۵ برای این روش لازم نیست).

**روش B — دستی:** سه سرویس بساز:

| سرویس | نوع | نام پیشنهادی |
|---|---|---|
| Web Service | Docker | booking-api |
| PostgreSQL | Database | booking-db |
| Redis | Database | booking-redis |

---

## ۴) آدرسهایی که باید از داشبورد Render کپی کنی (روش دستی)

هر رشته را از صفحهی سرویس دیتابیس → تب **Connections** کپی کن:

| # | کجا بگذاری | چه چیزی | نمونه | مقدار تو (کپی کن اینجا) |
|---|---|---|---|---|
| 1 | Web Service → Environment → `DB_URL` | رشته اتصال PostgreSQL (External Database URL) | `postgres://postgres:XXXX@dpg-abc123-a.onrender.com:5432/booking_db` | `____________________` |
| 2 | Web Service → Environment → `REDIS_URL` | رشته اتصال Redis (Connection String) | `rediss://default:XXXX@redis-abc123.onrender.com:6379` | `____________________` |

> اگر از Blueprint استفاده کنی این دو خودکار پر میشوند و لازم نیست کپی کنی.

---

## ۵) متغیرهای محیطی — با مقادیری که خودت مینویسی

در Web Service → **Environment** → Add Environment Variable:

| # | کلید | مقدار | Secret؟ |
|---|---|---|---|
| 3 | `ASPNETCORE_ENVIRONMENT` | `Production` | خیر |
| 4 | `MAIL_HOST` | سرور SMTP تو، مثلاً `smtp.gmail.com` | خیر |
| 5 | `MAIL_PORT` | مثلاً `587` | خیر |
| 6 | `MAIL_USERNAME` | یوزر SMTP، مثلاً `you@gmail.com` | خیر |
| 7 | `MAIL_PASSWORD` | پسورد/App Password SMTP | ✅ بله (تیک Secret) |
| 8 | `MAIL_FROM_ADDRESS` | مثلاً `no-reply@gmail.com` | خیر |
| 9 | `MAIL_FROM_NAME` | مثلاً `Booking System` | خیر |

> اگر ایمیل نمیخواهی، ردیفهای ۴ تا ۹ را نگذار (اختیاری هستند).
> در `render.yaml` هم اینها به صورت کامنت هستند — در صورت نیاز کامنت را بردار و برای `MAIL_PASSWORD` بنویس `sync: false` تا بعد از دیپلوی در داشبورد واردش کنی.

---

## ۶) تنظیمات داخل Web Service (داشبورد)

- [ ] **Runtime:** Docker (فیلد Start Command را خالی بگذار)
- [ ] **Health Check Path:** `/healthz`  ← حتماً
- [ ] **Region:** نزدیکترین به کاربرهایت
- [ ] **Auto-Deploy:** روشن
- [ ] **Port:** کاری نکن — اپ خودش روی متغیر `PORT` گوش میدهد

---

## ۷) آدرسهای بعد از دیپلوی

آدرس اپلیکیشن بعد از دیپلوی این شکلی میشود: `https://<name>.onrender.com`

| کار | آدرس | باید چه بدهد |
|---|---|---|
| چک سلامت | `https://____.onrender.com/healthz` | `{"status":"ok"}` |
| ساخت دیتابیس (فقط یک بار) | `https://____.onrender.com/setup` | `{"ok":true,...}` |
| ریست کامل دیتابیس (اختیاری) | `https://____.onrender.com/setup?fresh=1` | فقط با `ALLOW_DESTRUCTIVE_SETUP=true` |

آدرس اپ من: `https://__________________.onrender.com`

- [ ] `/healthz` جواب داد
- [ ] `/setup` جواب داد (جدول bookings + enum ساخته شد)

---

## ⚠️ هشدارها

- پلن رایگان Render، **PostgreSQL را بعد از ۳۰ روز حذف میکند**. برای پروژهی واقعی یا پلن پولی بگیر یا از دیتابیس خارجی (Neon / Supabase) استفاده کن و `DB_URL` آن را بگذار.
- پلن رایگان سرویسها را بعد از مدتی بیاستفاده **خواب** میکند؛ اولین درخواست بعد از بیداری کند است.
- هیچ پسوردی در ریپو یا `render.yaml` نگذار؛ مقادیر حساس فقط به صورت **Secret** در داشبورد Render.
