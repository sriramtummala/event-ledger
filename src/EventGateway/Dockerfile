FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY NuGet.Config .
COPY src/EventGateway/EventGateway.csproj src/EventGateway/
RUN dotnet restore src/EventGateway/EventGateway.csproj
COPY src/EventGateway/ src/EventGateway/
RUN dotnet publish src/EventGateway/EventGateway.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "EventGateway.dll"]
