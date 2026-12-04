# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props Ktv.slnx ./
COPY src/Ktv.Modules.Abstractions/Ktv.Modules.Abstractions.csproj src/Ktv.Modules.Abstractions/
COPY src/Ktv.Core/Ktv.Core.csproj src/Ktv.Core/
COPY src/Ktv.Modules.Filmix/Ktv.Modules.Filmix.csproj src/Ktv.Modules.Filmix/
COPY src/Ktv.Modules.Demo/Ktv.Modules.Demo.csproj src/Ktv.Modules.Demo/
COPY src/Ktv.Modules.Kinopub/Ktv.Modules.Kinopub.csproj src/Ktv.Modules.Kinopub/
COPY src/Ktv.Api/Ktv.Api.csproj src/Ktv.Api/
RUN dotnet restore src/Ktv.Api/Ktv.Api.csproj
COPY src/ src/
RUN dotnet publish src/Ktv.Api/Ktv.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_CLI_TELEMETRY_OPTOUT=1
COPY --from=build /app ./
# Сессии Kinopub (SQLite): папка принадлежит app, чтобы именованный том унаследовал права.
RUN mkdir -p /app/data && chown app:app /app/data
VOLUME /app/data
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "Ktv.Api.dll"]
