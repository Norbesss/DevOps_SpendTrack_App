FROM mcr.microsoft.com/dotnet/sdk:10.0.300-alpine3.23 AS build
WORKDIR /src
COPY Directory.Build.props global.json SpendTrack.slnx ./
COPY src/SpendTrack.Domain/*.csproj src/SpendTrack.Domain/packages.lock.json src/SpendTrack.Domain/
COPY src/SpendTrack.Application/*.csproj src/SpendTrack.Application/packages.lock.json src/SpendTrack.Application/
COPY src/SpendTrack.Infrastructure/*.csproj src/SpendTrack.Infrastructure/packages.lock.json src/SpendTrack.Infrastructure/
COPY src/SpendTrack.Api/*.csproj src/SpendTrack.Api/packages.lock.json src/SpendTrack.Api/
RUN dotnet restore src/SpendTrack.Api/SpendTrack.Api.csproj --locked-mode
COPY src/ src/
RUN dotnet publish src/SpendTrack.Api/SpendTrack.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-alpine3.24
RUN apk upgrade --no-cache
ARG SPENDTRACK_VERSION=dev
ARG SPENDTRACK_COMMIT=unknown
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
ENV SPENDTRACK_VERSION=$SPENDTRACK_VERSION
ENV SPENDTRACK_COMMIT=$SPENDTRACK_COMMIT
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "SpendTrack.Api.dll"]
