# syntax=docker/dockerfile:1

# ─────────────────────────────────────────────────────────────
# مرحله ۱: Build
# ─────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# اول فقط csproj کپی و restore می‌شود تا لایه‌ی restore کش شود
COPY Booking.Api.csproj .
RUN dotnet restore

COPY . .
RUN dotnet publish -c Release -o /app/publish --no-restore

# ─────────────────────────────────────────────────────────────
# مرحله ۲: Runtime
# ─────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# Render متغیر PORT را تزریق می‌کند — روی همان پورت گوش بده؛
# اگر PORT تعریف نشده بود (مثل اجرای محلی) روی 8080 می‌نشیند.
# (ASPNETCORE_URLS بر ASPNETCORE_HTTP_PORTS تصویر پایه اولویت دارد)
ENV ASPNETCORE_URLS="http://+:${PORT:-8080}"
ENV ASPNETCORE_ENVIRONMENT=Production
# غیرفعال‌کردن FileSystemWatcher برای appsettings — محدودیت inotify در کانتینرهای Render
ENV DOTNET_hostBuilder__reloadConfigOnChange=false

EXPOSE 8080

COPY --from=build /app/publish .
# فایل env که در ریپو کامیت شده — تا برنامه خودش مقادیر را از آن بخواند
# (اگر خواستی از روش امن‌تر استفاده کنی، این خط را بردار و مقادیر را در داشبورد Render بگذار)
COPY --from=build /src/.env.production ./

ENTRYPOINT ["dotnet", "Booking.Api.dll"]
