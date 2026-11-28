# Download the newest WinBloatFree release and start it.
# Contacts only api.github.com, github.com and objects.githubusercontent.com.
# This script does not send usage data.

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$admin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
    if ($PSCommandPath) {
        Start-Process powershell.exe -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
        exit
    }
    throw "WinBloatFree needs administrator rights. Open PowerShell as administrator and run this command again."
}

$dir = Join-Path $env:TEMP 'WinBloatFree'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
# /releases includes pre-releases. /releases/latest would skip them.
$releases = Invoke-RestMethod 'https://api.github.com/repos/21flux-japan/WinBloatFree/releases' -Headers @{ 'User-Agent' = 'WinBloatFree-install' }
if (-not $releases) { throw 'No releases were found.' }
$assets = @($releases)[0].assets
$exeUrl = ($assets | Where-Object name -eq 'WinBloatFree.exe').browser_download_url
$shaUrl = ($assets | Where-Object name -eq 'WinBloatFree.exe.sha256').browser_download_url
if (-not $exeUrl -or -not $shaUrl) { throw 'The newest release does not include WinBloatFree.exe and its SHA256 file.' }

$exe = Join-Path $dir 'WinBloatFree.exe'
$sha = Join-Path $dir 'WinBloatFree.exe.sha256'
$ProgressPreference = 'SilentlyContinue'
Invoke-WebRequest $exeUrl -OutFile $exe -UseBasicParsing
Invoke-WebRequest $shaUrl -OutFile $sha -UseBasicParsing
$expected = ((Get-Content $sha -Raw) -split '\s+')[0].Trim().ToLowerInvariant()
$actual = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant()
if ($expected -ne $actual) { throw "SHA256 mismatch (expected $expected, got $actual). The file was not started." }
Start-Process $exe
