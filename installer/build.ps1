# Crea l'installer di Shard Control: installer\dist\ShardControl-<versione>-Setup.msi
#   .\installer\build.ps1 -GestioProUrl https://api.shardpc.it
# Senza -GestioProUrl l'app resta nella versione Base: il PC non si puo' attivare.
param([string]$GestioProUrl = '', [string]$Version = '')
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$stage = Join-Path $PSScriptRoot 'obj\stage'
# la versione e' quella di Directory.Build.props: va alzata a ogni rilascio. -Version serve per le prove di aggiornamento
if (-not $Version) { $Version = ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version }
if ($GestioProUrl -and $GestioProUrl -notmatch '^https://[^/\s]+/?$') { throw "L'indirizzo di GestioPro deve avere la forma https://nome" }

function Invoke-Step([string]$name, [scriptblock]$step) {
    Write-Host "-> $name"
    & $step
    if ($LASTEXITCODE -ne 0) { throw "Non riuscito: $name" }
}

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }

Push-Location "$root\src\ShardControl.Ui"
try {
    if (-not (Test-Path node_modules)) { Invoke-Step 'pacchetti dell''interfaccia' { npm ci } }
    Invoke-Step 'interfaccia' { npm run build }
} finally { Pop-Location }

# self-contained: sul PC del cliente non serve installare .NET
$common = '-c', 'Release', '-r', 'win-x64', '--self-contained', '-p:DebugType=none', "-p:Version=$Version", '-p:SatelliteResourceLanguages=it', '-v', 'q', '--nologo'
Invoke-Step 'servizio' { dotnet publish "$root\src\ShardControl.Service" @common -o "$stage\service" }
Invoke-Step 'app nella barra' { dotnet publish "$root\src\ShardControl.Tray" @common -o "$stage\app" }

Remove-Item "$stage\service\appsettings.Development.json" -Force
# il servizio installato gira nell'ambiente Production: questo file vale solo dentro l'installer
$config = @{ ShardControl = @{ GestioProBaseUrl = $GestioProUrl } } | ConvertTo-Json
[IO.File]::WriteAllText("$stage\service\appsettings.Production.json", $config)

Invoke-Step 'MSI' {
    dotnet build "$PSScriptRoot\ShardControl.Installer.wixproj" -c Release -v m --nologo "-p:ProductVersion=$version" "-p:ServiceDir=$stage\service" "-p:AppDir=$stage\app"
}
$dist = New-Item -ItemType Directory -Force "$PSScriptRoot\dist"
$msi = Copy-Item "$PSScriptRoot\bin\Release\ShardControl-$version.msi" "$dist\ShardControl-$version-Setup.msi" -Force -PassThru
if (-not $GestioProUrl) { Write-Warning 'Nessun indirizzo di GestioPro: questo installer funziona solo come versione Base.' }
Write-Host ("{0} ({1:N0} MB)" -f $msi.FullName, ($msi.Length / 1MB))
