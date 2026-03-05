FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine AS base
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:8.0-alpine AS build
WORKDIR /src

# Copy project files
COPY shared/ALMora.Shared.csproj shared/
COPY worker-service/ALMora.Worker.csproj worker-service/
RUN dotnet restore worker-service/ALMora.Worker.csproj

# Copy source code
COPY shared/ shared/
COPY worker-service/ worker-service/
RUN dotnet build worker-service/ALMora.Worker.csproj -c Release -o /app/build

FROM build AS publish
RUN dotnet publish worker-service/ALMora.Worker.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .

ENTRYPOINT ["dotnet", "ALMora.Worker.dll"]
