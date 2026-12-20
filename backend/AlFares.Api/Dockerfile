FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY backend/AlFares.Api/AlFares.Api.csproj backend/AlFares.Api/
RUN dotnet restore backend/AlFares.Api/AlFares.Api.csproj

COPY backend/AlFares.Api/ backend/AlFares.Api/
RUN dotnet publish backend/AlFares.Api/AlFares.Api.csproj --configuration Release --output /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
COPY backend/database/001_initial_schema.sql ./database/001_initial_schema.sql
USER $APP_UID
ENTRYPOINT ["dotnet", "AlFares.Api.dll"]
