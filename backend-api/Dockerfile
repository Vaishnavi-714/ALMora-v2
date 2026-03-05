FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:8.0-alpine AS build
WORKDIR /src

# Copy project files
COPY shared/ALMora.Shared.csproj shared/
COPY backend-api/ALMora.Api.csproj backend-api/
RUN dotnet restore backend-api/ALMora.Api.csproj

# Copy source code
COPY shared/ shared/
COPY backend-api/ backend-api/
RUN dotnet build backend-api/ALMora.Api.csproj -c Release -o /app/build

FROM build AS publish
RUN dotnet publish backend-api/ALMora.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Development

ENTRYPOINT ["dotnet", "ALMora.Api.dll"]
