FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props global.json ./
COPY src/ src/
RUN dotnet publish src/AgroFleet.Api/AgroFleet.Api.csproj -c Release -o /output
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /output .
USER $APP_UID
ENTRYPOINT ["dotnet", "AgroFleet.Api.dll"]
