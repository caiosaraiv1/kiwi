# Builds the zip of a release: artifacts/Kiwi-<version>-win-x64.zip. The version is the one in Kiwi.App.csproj.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'src/Kiwi.App/Kiwi.App.csproj'
$version = ([xml](Get-Content $project -Raw)).SelectSingleNode('//Version').InnerText
$artifacts = Join-Path $root 'artifacts/release'
$folder = Join-Path $artifacts 'Kiwi'
$zip = Join-Path $artifacts "Kiwi-$version-win-x64.zip"

& (Join-Path $PSScriptRoot 'get-presentmon.ps1')
if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }

# With .NET inside, so that there is nothing to install. No symbols: they carry the paths of this computer.
dotnet publish $project -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:DebugType=none -o $folder --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'O dotnet publish falhou.' }

# LibreHardwareMonitor only uses these on Linux.
Remove-Item (Join-Path $folder '*MonoPosixHelper.dll')

$licenses = New-Item -ItemType Directory (Join-Path $folder 'licenses')
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $folder 'LICENSE.txt')
Copy-Item (Join-Path $root 'licenses/*'), (Join-Path $root 'src/Kiwi.Report/Assets/*-LICENSE.txt') $licenses
$dotnet = Split-Path (Get-Command dotnet).Source
Copy-Item (Join-Path $dotnet 'LICENSE.txt') (Join-Path $licenses 'dotnet-LICENSE.txt')
Copy-Item (Join-Path $dotnet 'ThirdPartyNotices.txt') (Join-Path $licenses 'dotnet-ThirdPartyNotices.txt')

foreach ($file in 'Kiwi.exe', 'PresentMon.exe', 'e_sqlite3.dll', 'licenses/uPlot-LICENSE.txt', 'licenses/MPL-2.0.txt') {
    if (-not (Test-Path (Join-Path $folder $file))) { throw "Falta $file no pacote." }
}

if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive $folder $zip
Write-Host "Pacote em $zip"
