param([ValidateSet('esp32c6','esp32s3','esp32p4')][string]$Target,
    [Parameter(Mandatory=$true)][string]$OutputRoot,
    [Parameter(Mandatory=$true)][string]$Sdk,
    [Parameter(Mandatory=$true)][string]$IdfToolsRoot,
    [Parameter(Mandatory=$true)][string]$PythonEnv)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $OutputRoot).Path
$fw=Join-Path $root "fw/$Target"
$wk=Join-Path $root "tmp/$Target";New-Item -ItemType Directory -Force -Path $wk|Out-Null
$env:TEMP=$env:TMP=$wk
$env:IDF_PATH=(Resolve-Path -LiteralPath $Sdk).Path
$env:IDF_TOOLS_PATH=(Resolve-Path -LiteralPath $IdfToolsRoot).Path
$env:IDF_PYTHON_ENV_PATH=(Resolve-Path -LiteralPath $PythonEnv).Path
$py=Join-Path $PythonEnv 'Scripts/python.exe'
$env:PATH=(Join-Path $PythonEnv 'Scripts')+';'+$env:PATH
$env:IDF_COMPONENT_MANAGER='0'
$env:CCACHE_DIR=(Join-Path $root 'ccache')
$exports=& $py "$Sdk/tools/idf_tools.py" export --format key-value
if($LASTEXITCODE -ne 0){throw 'idf_tools.py export failed'}
foreach($line in $exports){if($line -match '^([A-Za-z_][A-Za-z_0-9]*)=(.*)$'){
    $k=$Matches[1];$v=$Matches[2].Replace('%PATH%',$env:PATH).Replace('$PATH',$env:PATH)
    [Environment]::SetEnvironmentVariable($k,$v,'Process')
}}
Push-Location -LiteralPath $fw
try{
    $build=Join-Path $fw 'build'
    & $py "$Sdk/tools/idf.py" -B $build -D "IDF_TARGET=$Target" reconfigure *> (Join-Path $root "$Target-configure.log")
    if($LASTEXITCODE -ne 0){Get-Content (Join-Path $root "$Target-configure.log") -Tail 18;throw 'IDF reconfigure failed'}
    cmake --build $build --parallel 5 *> (Join-Path $root "$Target-build.log")
    if($LASTEXITCODE -ne 0){Get-Content (Join-Path $root "$Target-build.log") -Tail 20;throw 'IDF build failed'}
    $cfg=Get-Content '.esp32mx/sdkconfig'
    $wanted=if($Target -eq 'esp32s3'){@('CONFIG_RTC_CLK_CAL_CYCLES=1234','CONFIG_ESP_DEFAULT_CPU_FREQ_MHZ=160','CONFIG_ESPTOOLPY_FLASHFREQ="40m"','CONFIG_SPIRAM_SPEED=40','CONFIG_PM_ENABLE=y')}elseif($Target -eq 'esp32c6'){@('CONFIG_RTC_CLK_CAL_CYCLES=777','CONFIG_ESP_DEFAULT_CPU_FREQ_MHZ=160')}else{@('CONFIG_IDF_TARGET="esp32p4"')}
    foreach($v in $wanted){if($cfg -cnotcontains $v){throw "Official SDK did not accept $v"}; "PASS $v"}
    Get-ChildItem $build -Filter '*.bin'|Select-Object Name,Length
}finally{Pop-Location}
