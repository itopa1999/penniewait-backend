
# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy solution and project files
COPY PennieWait.sln ./
COPY PennieWait.Api/PennieWait.Api.csproj PennieWait.Api/
COPY PennieWait.Application/PennieWait.Application.csproj PennieWait.Application/
COPY PennieWait.Domain/PennieWait.Domain.csproj PennieWait.Domain/
COPY PennieWait.Infrastructure/PennieWait.Infrastructure.csproj PennieWait.Infrastructure/
COPY PennieWait.Shared/PennieWait.Shared.csproj PennieWait.Shared/

# Restore API and referenced projects
RUN dotnet restore PennieWait.Api/PennieWait.Api.csproj --runtime linux-x64

# Install EF Core CLI.
# Ideally, match this version to your EF Core package version.
RUN dotnet tool install --global dotnet-ef --version 10.0.15
ENV PATH="${PATH}:/root/.dotnet/tools"

# Copy the remaining source, including Infrastructure migrations
COPY . .

# Publish API
RUN dotnet publish PennieWait.Api/PennieWait.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish

# Generate a migration executable
RUN dotnet ef migrations bundle \
    --project PennieWait.Infrastructure \
    --startup-project PennieWait.Api \
    --configuration Release \
    --runtime linux-x64 \
    --self-contained \
    --output /app/migrate


# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends tzdata \
    && rm -rf /var/lib/apt/lists/*

ENV TZ=Africa/Lagos

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /app/publish .
COPY --from=build /app/migrate /app/migrate
COPY docker-entrypoint.sh /app/docker-entrypoint.sh

RUN chmod +x /app/migrate /app/docker-entrypoint.sh

ENTRYPOINT ["/app/docker-entrypoint.sh"]
