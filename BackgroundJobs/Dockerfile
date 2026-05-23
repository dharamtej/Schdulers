# ── Stage 1: Build ──────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project files for layer-cached restore
COPY CareerPandaWeb/CareerPandaWeb.csproj  CareerPandaWeb/
COPY CareerPandaBL/CareerPandaBL.csproj    CareerPandaBL/
COPY DataAccess/DataAccess.csproj          DataAccess/
COPY Framework/Framework.csproj            Framework/

RUN dotnet restore "CareerPandaWeb/CareerPandaWeb.csproj"

# Copy full source and publish
COPY . .
RUN dotnet publish "CareerPandaWeb/CareerPandaWeb.csproj" \
    -c Release -o /app/publish /p:UseAppHost=false

# ── Stage 2: Runtime ────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# Railway sets $PORT dynamically — ASP.NET Core reads ASPNETCORE_URLS
ENV ASPNETCORE_URLS=http://+:${PORT:-8080}
ENV ASPNETCORE_ENVIRONMENT=Production

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "CareerPanda.Web.dll"]
