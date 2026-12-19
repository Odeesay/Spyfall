ARG DOTNET_VERSION=10.0

FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
WORKDIR /src

COPY src/Spyfall.Contracts/Spyfall.Contracts.csproj src/Spyfall.Contracts/
COPY src/Spyfall.Domain/Spyfall.Domain.csproj src/Spyfall.Domain/
COPY src/Spyfall.Grains/Spyfall.Grains.csproj src/Spyfall.Grains/
COPY src/Spyfall.Server/Spyfall.Server.csproj src/Spyfall.Server/

RUN dotnet restore src/Spyfall.Server/Spyfall.Server.csproj

COPY src/ src/
RUN dotnet publish src/Spyfall.Server/Spyfall.Server.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS final
WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 8080
ENTRYPOINT ["dotnet", "Spyfall.Server.dll"]