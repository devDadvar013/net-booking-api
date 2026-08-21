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

EXPOSE 8080

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "Booking.Api.dll"]
