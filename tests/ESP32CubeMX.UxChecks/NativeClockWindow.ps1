[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateScript({Test-Path -LiteralPath $_ -PathType Leaf})][string]$Exe,
    [string]$Python = "python"
)
# Uses native Windows UIA3. Set PYTHONPATH to an isolated install or pass a venv Python.
# No package installation, network request or desktop-wide mouse / keyboard injection by this runner.
$env:PYTHONIOENCODING = "utf-8"
& $Python (Join-Path $PSScriptRoot "native_clock_window.py") (Resolve-Path -LiteralPath $Exe).Path
exit $LASTEXITCODE