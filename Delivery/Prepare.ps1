[CmdletBinding()]
param([switch]$Build,[string]$Output='F:\ArcStudio\Tasks\main\Updater\Delivery')
$ErrorActionPreference='Stop'
$src=Split-Path $PSScriptRoot -Parent
$proj=Join-Path $src 'NexusStudio.csproj'
$v=([xml](Get-Content $proj -Raw)).Project.PropertyGroup.Version
if($v -cnotmatch '^(0|[1-9]\d{0,4})\.(0|[1-9]\d{0,4})\.(0|[1-9]\d{0,4})$'){throw 'Expected X.Y.Z'}
$base="NexusStudio-$v"
$plan=[ordered]@{
    repository='JoickHesen/AICodingTools'
    tag_name="v$v"
    name="Nexus Studio v$v"
    make_latest='true'
    draft=$false
    prerelease=$false
    body=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Notes.md'))
}
$assets=@("$base-Setup.exe","$base-Portable.zip")
$plan|ConvertTo-Json
$assets
if(!$Build){return}
if(!( [IO.Path]::IsPathRooted($Output)) -or (Test-Path $Output)){throw 'Choose an unused absolute output path'}
$env:CODEX_AUX_ROOT=$Output
$env:TEMP=$env:TMP=$env:TMPDIR=Join-Path $Output 'Temp'
$env:DOTNET_CLI_HOME=$env:TEMP
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
New-Item -ItemType Directory -Path $env:TEMP | Out-Null
$stage=Join-Path $Output 'App'
dotnet publish $proj -c Release --no-restore --disable-build-servers -m:1 -p:UseSharedCompilation=false -o $stage
if($LASTEXITCODE){throw 'Local publish failed'}
if([Reflection.AssemblyName]::GetAssemblyName("$stage\NexusStudio.dll").Version.ToString(3) -ne $v){throw 'Wrong version'}
if(Get-ChildItem $stage -Recurse -Force | Where-Object {$_.Name -in @('Data','WebView','workspace.json','.nexus-updates') -or $_.Attributes -band [IO.FileAttributes]::ReparsePoint}){throw 'Unsafe output'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=Join-Path $Output $assets[1]
$exe=Join-Path $Output $assets[0]
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$zip)
$code=(Get-Content "$PSScriptRoot\Setup.cs.txt" -Raw -Encoding UTF8).Replace('@VERSION@',$v).Replace('@HASH@',(Get-FileHash $zip).Hash)
$code | Set-Content "$env:TEMP\Setup.cs" -Encoding UTF8
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 "/win32icon:$src\NexusStudio.ico" "/out:$exe" "/resource:$zip,portable.zip" /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:Microsoft.CSharp.dll "$env:TEMP\Setup.cs"
if($LASTEXITCODE){throw 'Installer build failed'}
$plan|ConvertTo-Json|Set-Content "$Output\release.json" -Encoding UTF8
Get-FileHash $exe,$zip | ForEach-Object {"$($_.Hash)  $(Split-Path $_.Path -Leaf)"} | Set-Content "$Output\SHA256SUMS.txt" -Encoding ascii
