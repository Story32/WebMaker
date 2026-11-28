# 1) Byg React-frontend
FROM node:22-alpine AS web
WORKDIR /src/frontend
COPY frontend/package*.json ./
RUN npm ci
COPY frontend/ ./
RUN npx tsc -b && npx vite build --outDir /out/wwwroot --emptyOutDir

# 2) Byg .NET API
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS api
WORKDIR /src
COPY backend/WebMaker.Api/WebMaker.Api.csproj backend/WebMaker.Api/
RUN dotnet restore backend/WebMaker.Api/WebMaker.Api.csproj
COPY backend/ backend/
RUN dotnet publish backend/WebMaker.Api/WebMaker.Api.csproj -c Release -o /app --no-restore

# 3) Runtime
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /out/wwwroot ./wwwroot
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "WebMaker.Api.dll"]
