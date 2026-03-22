# This stage is used when running from VS in fast mode
FROM --platform=linux/amd64 mcr.microsoft.com/dotnet/aspnet:10.0 AS base

# Switch to root to install dependencies and binaries
USER root
WORKDIR /app
EXPOSE 5001

# 1. Install dependencies, yt-dlp, and FFmpeg
RUN apt-get update && \
    apt-get install -y --no-install-recommends \
        ffmpeg \
        python3 \
        curl && \
    curl -L https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp \
        -o /usr/local/bin/yt-dlp && \
    chmod +x /usr/local/bin/yt-dlp && \
    rm -rf /var/lib/apt/lists/*
# Switch back to the app user if you want to follow VS security defaults, 
# but ensure your 'uploads' folder permissions match this UID.
USER $APP_UID

# This stage is used to build the service project
FROM --platform=linux/amd64 mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Walkabout.csproj", "."]
RUN dotnet restore "./Walkabout.csproj"
COPY . .
WORKDIR "/src/."
RUN dotnet build -maxcpucount --no-incremental    "./Walkabout.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish -maxcpucount --no-incremental  "./Walkabout.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Walkabout.dll"]