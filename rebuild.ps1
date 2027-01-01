# MD Web - rebuild the app locally
# Run in PowerShell from the ASP folder:
#   .\rebuild.ps1                     Release build (restore + build), output in build_log.txt
#   .\rebuild.ps1 -Clean              wipe bin / obj / publish first (after package or SDK changes, odd build errors)
#   .\rebuild.ps1 -Publish            also run the same publish as the Dockerfile and check its output
#   .\rebuild.ps1 -Configuration Debug
param([ValidateSet("Release","Debug")][string]$Configuration = "Release", [switch]$Clean, [switch]$Publish)
$ErrorActionPreference = "Continue"
Set-Location $PSScriptRoot
$log = Join-Path $PSScriptRoot "build_log.txt"
function Fail($msg) { Write-Host $msg -ForegroundColor Red; exit 1 }

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Fail ".NET SDK not found. Install the .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0" }
[xml]$proj = Get-Content "Md.Web\Md.Web.csproj"
$version = "$(($proj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version)".Trim()
Write-Host "== MD Web $version - $Configuration build (SDK $(dotnet --version))" -ForegroundColor Cyan

# A running local copy locks the DLLs
Get-Process Md.Web -ErrorAction SilentlyContinue | Stop-Process -Force

if ($Clean) {
    Write-Host "== Clean (bin, obj, publish)" -ForegroundColor Cyan
    foreach ($d in "Md.Web\bin", "Md.Web\obj", "publish") {
        if (Test-Path $d) { Remove-Item $d -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

Write-Host "== Restore" -ForegroundColor Cyan
dotnet restore Md.sln --nologo -v:minimal
if ($LASTEXITCODE -ne 0) { Fail "Restore failed (network / NuGet sign-in?)." }

Write-Host "== Build" -ForegroundColor Cyan
dotnet build Md.sln -c $Configuration --no-restore --nologo -v:minimal | Tee-Object -FilePath $log
$rc = $LASTEXITCODE
$warnings = @(Select-String -Path $log -Pattern ': warning ' -ErrorAction SilentlyContinue).Count
if ($rc -ne 0) { Fail "BUILD FAILED - errors are in build_log.txt (paste them to Claude)." }
Write-Host "   build OK ($warnings warning line(s))"

if ($Publish) {
    Write-Host "== Publish check (same steps as the Dockerfile)" -ForegroundColor Cyan
    $out = Join-Path $PSScriptRoot "publish"
    if (Test-Path $out) { Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue }
    dotnet publish Md.Web\Md.Web.csproj -c Release -o $out /p:UseAppHost=false --nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { Fail "Publish failed - the container image build would fail too." }
    if (-not (Get-ChildItem "$out\wwwroot\_framework" -Filter "blazor.web*.js" -ErrorAction SilentlyContinue)) {
        Fail "Publish output has no wwwroot\_framework\blazor.web.js (production would show a blank page)." }
    Write-Host "   publish output OK"
}
Write-Host "Rebuild done - MD Web $version." -ForegroundColor Green
exit 0
