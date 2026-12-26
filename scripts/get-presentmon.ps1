# Downloads the pinned PresentMon console build to tools/PresentMon.exe.
$ErrorActionPreference = 'Stop'
# The progress bar makes downloads extremely slow on Windows PowerShell 5.1.
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$url = 'https://github.com/GameTechDev/PresentMon/releases/download/v2.6.1/PresentMon-2.6.1-x64.exe'
$expected = '809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a'
$toolsDir = Join-Path (Split-Path $PSScriptRoot -Parent) 'tools'
$target = Join-Path $toolsDir 'PresentMon.exe'

if ((Test-Path $target) -and (Get-FileHash $target -Algorithm SHA256).Hash -eq $expected) {
    Write-Host "PresentMon já está em $target"
    exit 0
}

New-Item -ItemType Directory -Force $toolsDir | Out-Null
Invoke-WebRequest -Uri $url -OutFile $target -UseBasicParsing

$actual = (Get-FileHash $target -Algorithm SHA256).Hash
if ($actual -ne $expected) {
    Remove-Item $target -Force
    Write-Error "SHA256 do PresentMon não confere (obtido: $actual). Arquivo apagado."
    exit 1
}
Write-Host "PresentMon baixado em $target"
