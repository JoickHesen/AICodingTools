$ErrorActionPreference='Stop'
$src=$PSScriptRoot
$project=Split-Path -Path $src -Parent
$root=Join-Path $project 'Tasks\DesktopV1'
$release=Join-Path $project 'Releases\NexusStudio'
$env:CODEX_AUX_ROOT=$root
$env:TEMP=$env:TMP=$env:TMPDIR=Join-Path $root 'Temp'
$env:DOTNET_CLI_HOME=Join-Path $env:TEMP 'dotnet'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$env:NUGET_PACKAGES=Join-Path $root 'Packages'
$env:NUGET_HTTP_CACHE_PATH=Join-Path $env:TEMP 'NuGet'
New-Item -Path $env:TEMP -ItemType Directory -Force | Out-Null
if(Get-Process -Name NexusStudio -ErrorAction SilentlyContinue){ throw 'Close Nexus Studio before publishing.' }
$proj=Join-Path $src 'NexusStudio.csproj'
dotnet restore $proj --source https://api.nuget.org/v3/index.json --disable-parallel
if($LASTEXITCODE -ne 0){throw 'Restore failed'}
dotnet publish $proj -c Release --no-restore --disable-build-servers -m:1 -p:UseSharedCompilation=false -o $release
if($LASTEXITCODE -ne 0){throw 'Publish failed'}
