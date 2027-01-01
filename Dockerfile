# MD Web - container image for Azure Container Apps
# Build in the cloud (no Docker Desktop needed), from the ASP folder:
#   az acr build -r <acr-name> -t mdweb:1.0.0 .

# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Copy ALL sources before restore: .NET 10 only adds the package that carries
# _framework/blazor.web.js when .razor files exist at restore time (else blank page).
# nuget.config + nuget/ = the AmSpec.Web.Shared local feed (decision 0.1): the cloud build sees only what is copied here
COPY Directory.Packages.props Directory.Build.props nuget.config ./
COPY nuget/ nuget/
COPY Md.Web/ Md.Web/
RUN dotnet publish Md.Web/Md.Web.csproj -c Release -o /app/publish /p:UseAppHost=false \
 && test -n "$(find /app/publish/wwwroot/_framework -name 'blazor.web*.js' 2>/dev/null)"

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
# fonts for ClosedXML column sizing in the Excel exports
RUN apt-get update \
 && apt-get install -y --no-install-recommends fonts-liberation fonts-dejavu-core \
 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true

EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Md.Web.dll"]
