FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/StockApi/StockApi.csproj src/StockApi/
RUN dotnet restore src/StockApi/StockApi.csproj

COPY src/StockApi/ src/StockApi/
COPY samples/ samples/
RUN dotnet publish src/StockApi/StockApi.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
COPY --from=build /src/samples ./samples

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "StockApi.dll"]
