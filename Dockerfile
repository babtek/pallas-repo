FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Pallas.sln ./
COPY src/Pallas/Pallas.csproj src/Pallas/
COPY tests/Pallas.Tests/Pallas.Tests.csproj tests/Pallas.Tests/
RUN dotnet restore

COPY . .
RUN dotnet test --configuration Release --no-restore
RUN dotnet publish src/Pallas/Pallas.csproj --configuration Release --no-restore --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 5085
ENTRYPOINT ["dotnet", "Pallas.dll"]
