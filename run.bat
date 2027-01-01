@echo off
rem MD web app - run locally (Development: dev sign-in page, detailed errors)
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET SDK not found. Install the .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0
  exit /b 1
)

rem Trust the local HTTPS development certificate (asks once)
dotnet dev-certs https --check --trust >nul 2>nul || dotnet dev-certs https --trust

rem Sign in to Azure once (az login) - the connection string uses Active Directory Default for AmspecMDM
set ASPNETCORE_ENVIRONMENT=Development
echo Starting MD on https://localhost:7251  (Ctrl+C to stop)
start "" https://localhost:7251
dotnet run --project Md.Web\Md.Web.csproj --launch-profile https
