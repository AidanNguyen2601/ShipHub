# 1. Giao diện web
FROM node:22-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npm run build

# 2. Máy chủ
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Ship.Api/Ship.Api.csproj Ship.Api/
RUN dotnet restore Ship.Api/Ship.Api.csproj
COPY src/Ship.Api/ Ship.Api/
COPY --from=web /web/dist Ship.Api/wwwroot/
RUN dotnet publish Ship.Api/Ship.Api.csproj -c Release -o /app --no-restore

# 3. Bản chạy
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app ./
RUN mkdir -p /data/files && chown -R $APP_UID /data
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080 Storage__Path=/data/files
EXPOSE 8080
ENTRYPOINT ["dotnet", "Ship.Api.dll"]
