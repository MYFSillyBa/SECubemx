# Re-runs the focused desktop/configuration regression suites. Does not flash or publish.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$IdfPath,
    [string]$CCompiler,
    [switch]$CheckRegistry,
    [switch]$CompileEspExample
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
if (-not (Test-Path -LiteralPath (Join-Path $IdfPath 'tools/idf.py'))) { throw 'Provide the path to an installed ESP-IDF SDK (5.5.x recommended).' }
$logs = Join-Path ([IO.Path]::GetTempPath()) ('secubemx-regression-' + (Get-Date -Format yyyyMMdd-HHmmss) + '-' + (New-Guid).Guid.Substring(0,8))
[IO.Directory]::CreateDirectory($logs) | Out-Null
$failures = New-Object 'System.Collections.Generic.List[string]'
function Run-Suite([string]$name,[string[]]$options) {
    $project = Join-Path $repo ("tests/ESP32CubeMX." + $name + "/ESP32CubeMX." + $name + ".csproj")
    Write-Host "== $name =="
    $out = Join-Path $logs ($name + '.log')
    & dotnet run --project $project -c Release --artifacts-path (Join-Path $logs 'compiled') -- @options 2>&1 | Tee-Object -FilePath $out
    if ($LASTEXITCODE -ne 0) { $failures.Add($name) }
}
Run-Suite 'EspClockEditChecks' @($IdfPath)
Run-Suite 'EspWorkflowChecks' @()
Run-Suite 'EspUiWorkflowChecks' @($IdfPath)
Run-Suite 'UxChecks' @()
$integration = @()
if ($CCompiler) { $integration += @('--suites','--sdk',$IdfPath,'--cc',$CCompiler) }
if ($CompileEspExample -and -not $CCompiler) { throw 'Pass -CCompiler with -CompileEspExample to run the integration suite.' }
if ($CheckRegistry) { $integration += '--online' }
if ($CompileEspExample) { $integration += '--verify-sdk' }
Run-Suite 'IntegrationRegression' $integration
Write-Host "Logs: $logs"
if ($failures.Count -gt 0) { throw ('Failed suites: ' + ($failures -join ', ')) }
