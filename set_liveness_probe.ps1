# mdm-web - liveness probe on /healthz (standard #4, 31 Dec 2026).   .\set_liveness_probe.ps1
# Container Apps restarts the replica when the process stops answering; the probe is liveness only (no database call),
# so a SQL hiccup never restarts a healthy app. Every 60 s, 3 failures (decided 31 Dec 2026 - internal apps, quiet log).
# Safe to re-run; called by create_azure_container.ps1 and usable alone.
# The az CLI has no probe flag, so the app definition is read as JSON, the probe is set and the definition is written back
# with --yaml (YAML accepts JSON). Only the probes of the first container change.
param(
    [string]$App  = "mdm-web",
    [string]$Rg   = "rg-mdm-web",
    [string]$Path = "/healthz",
    [int]$Port    = 8080,        # the port the process listens on (ASPNETCORE_HTTP_PORTS), not the ingress port
    [string]$Subscription = ""
)
$ErrorActionPreference = "Stop"
if ($Subscription) { az account set --subscription $Subscription }
$json = az containerapp show -n $App -g $Rg -o json | Out-String
if ($LASTEXITCODE -ne 0 -or -not $json.Trim()) { throw "Container app $App ($Rg) not found." }
$def = $json | ConvertFrom-Json
$c = $def.properties.template.containers[0]
$probe = [ordered]@{
    type = "Liveness"
    httpGet = [ordered]@{ path = $Path; port = $Port; scheme = "HTTP" }
    initialDelaySeconds = 15; periodSeconds = 60; timeoutSeconds = 5; failureThreshold = 3   # 60 s x 3 = a hung replica restarts within ~3 min
}
$existing = @($c.probes | Where-Object { $_.type -eq "Liveness" -and $_.httpGet.path -eq $Path -and $_.httpGet.port -eq $Port })
if ($existing.Count -gt 0) { Write-Host "   liveness probe $Path`:$Port already set on $App - nothing to do"; exit 0 }
$others = @($c.probes | Where-Object { $_.type -ne "Liveness" })
$c | Add-Member -NotePropertyName probes -NotePropertyValue @($others + $probe) -Force
# the export carries the current revisionSuffix (release.ps1 sets v<ver>-<stamp>); a new revision must not reuse it
$def.properties.template | Add-Member -NotePropertyName revisionSuffix -NotePropertyValue ("probe-" + (Get-Date -Format "MMddHHmm")) -Force
$file = Join-Path ([IO.Path]::GetTempPath()) "$App-probe.json"
# no BOM: Windows PowerShell's -Encoding utf8 writes one, and the CLI's YAML parser then reads the whole file as plain text
[IO.File]::WriteAllText($file, ($def | ConvertTo-Json -Depth 64), (New-Object System.Text.UTF8Encoding($false)))
az containerapp update -n $App -g $Rg --yaml $file -o none
if ($LASTEXITCODE -ne 0) { throw "az containerapp update --yaml failed (definition kept in $file)." }
Remove-Item $file -ErrorAction SilentlyContinue
az containerapp show -n $App -g $Rg --query "properties.template.containers[0].probes" -o table
Write-Host "   liveness probe set: GET $Path on port $Port every 60 s, restart after 3 failures (new revision created)" -ForegroundColor Green
