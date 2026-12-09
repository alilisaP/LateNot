# The API. Build context is the repository root: docker compose build api
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props ./
COPY backend backend
RUN dotnet restore backend/src/LateNot.Api/LateNot.Api.csproj
RUN dotnet publish backend/src/LateNot.Api/LateNot.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# The base image ships an unprivileged user; the API needs no more.
USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "LateNot.Api.dll"]
