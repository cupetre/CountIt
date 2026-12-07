# One image: the API, which also serves the finished web app.
FROM node:24 AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npx ng build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY api/src/Pantry.Api/Pantry.Api.csproj api/src/Pantry.Api/
RUN dotnet restore api/src/Pantry.Api/Pantry.Api.csproj
COPY api/src/ api/src/
RUN dotnet publish api/src/Pantry.Api/Pantry.Api.csproj -c Release -o /out --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /out ./
COPY --from=web /web/dist/web/browser ./wwwroot
# Receipts and login keys live in /data, a volume. The app runs as the unprivileged "app" user.
RUN mkdir -p /data/receipts /data/keys && chown -R app:app /data
USER app
ENV ASPNETCORE_URLS=http://+:8080 \
    Web__Root=/app/wwwroot \
    Storage__ReceiptsPath=/data/receipts \
    Storage__KeysPath=/data/keys
EXPOSE 8080
ENTRYPOINT ["dotnet", "Pantry.Api.dll"]
