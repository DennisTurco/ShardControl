# Prova l'installer su questo PC, da amministratore: installa, controlla, aggiorna (se c'e' -Nuovo) e disinstalla.
#   .\installer\prova.ps1 -Msi ShardControl-0.1.0-Setup.msi [-Nuovo ShardControl-0.1.1-Setup.msi] [-Tieni]
# Storico e collegamento a Shard restano. Con -Tieni l'app resta installata.
param([Parameter(Mandatory)][string]$Msi, [string]$Nuovo = '', [switch]$Tieni)
$ErrorActionPreference = 'Stop'
$errori = 0
function Test-Punto([string]$nome, [bool]$ok, [string]$nota = '') {
    if (-not $ok) { $script:errori++ }
    Write-Host ("{0} {1} {2}" -f $(if ($ok) { 'OK ' } else { 'NO ' }), $nome, $nota) -ForegroundColor $(if ($ok) { 'Green' } else { 'Red' })
}
function Invoke-Msi([string]$azione, [string]$file) {
    $log = Join-Path $env:TEMP ("shardcontrol-msi-{0:HHmmss}.log" -f (Get-Date))
    $p = Start-Process msiexec.exe -ArgumentList "$azione `"$file`" /qn /norestart /l*v `"$log`"" -Wait -PassThru
    Test-Punto "msiexec $azione" ($p.ExitCode -eq 0) "codice $($p.ExitCode) - $log"
}

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) { throw 'Serve un PowerShell aperto come amministratore.' }
$Msi = (Resolve-Path $Msi).Path
if ($Nuovo) { $Nuovo = (Resolve-Path $Nuovo).Path }
if (-not (Get-Service ShardControl -ErrorAction SilentlyContinue) -and (Get-NetTCPConnection -LocalPort 47821 -State Listen -ErrorAction SilentlyContinue)) {
    throw 'La porta 47821 e'' occupata: chiudi prima lo Shard Control avviato a mano.'
}

$program = Join-Path $env:ProgramFiles 'Shard\Shard Control'
$data = Join-Path $env:ProgramData 'Shard\ShardControl'
$run = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run'
$link = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\Shard Control.lnk'
$prima = @(Get-ChildItem $data -File -ErrorAction SilentlyContinue | Where-Object Name -in 'history.db', 'device.json' | ForEach-Object Name)

function Test-Installazione {
    $s = Get-CimInstance Win32_Service -Filter "Name='ShardControl'"
    Test-Punto 'servizio acceso, automatico, LocalSystem' ($s.State -eq 'Running' -and $s.StartMode -eq 'Auto' -and $s.StartName -eq 'LocalSystem') "$($s.State) $($s.StartMode) $($s.StartName)"
    $risposta = $null
    foreach ($i in 1..20) { try { $risposta = Invoke-RestMethod http://127.0.0.1:47821/api/health; break } catch { Start-Sleep 1 } }
    Test-Punto 'il servizio risponde' ($risposta.status -eq 'ok') "versione $($risposta.version)"
    Test-Punto 'app all''accesso' ([string](Get-ItemProperty $run).'Shard Control' -match 'ShardControl\.exe')
    Test-Punto 'voce nel menu Start' (Test-Path $link)

    $token = Join-Path $data 'ui-token'
    function Get-Utenti([string]$p) { @((Get-Acl $p).Access | Where-Object { $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value -in 'S-1-5-32-545', 'S-1-5-11', 'S-1-1-0' }) }
    Test-Punto 'gli utenti leggono il token' ((Get-Utenti $token).Count -gt 0)
    $scrittura = Get-Utenti $data | Where-Object { $_.FileSystemRights -band [Security.AccessControl.FileSystemRights]::CreateFiles }
    Test-Punto 'gli utenti non scrivono nella cartella dei dati' (-not $scrittura)
    Test-Punto 'gli utenti non leggono lo storico' ((Get-Utenti (Join-Path $data 'history.db')).Count -eq 0)

    # controlli veri fatti come LocalSystem
    $h = @{ 'X-ShardControl-Token' = (Get-Content $token -Raw).Trim() }
    $c = Invoke-RestMethod -Method Post -Headers $h http://127.0.0.1:47821/api/checkup
    $ko = @($c.checks | Where-Object { $_.status -notin 'ok', 'warning', 'critical', 'info' } | ForEach-Object { "$($_.title) ($($_.status))" })
    Test-Punto 'check-up' ($c.checks.Count -gt 0) "Shard Score $($c.score); da guardare: $(if ($ko) { $ko -join ', ' } else { 'niente' })"
}

Write-Host "`nInstallazione"
Invoke-Msi '/i' $Msi
Test-Installazione

if ($Nuovo) {
    Write-Host "`nAggiornamento con l'app aperta"
    Start-Process (Join-Path $program 'App\ShardControl.exe') -ArgumentList '--minimized'
    Start-Sleep 3
    Test-Punto 'app aperta' ([bool](Get-Process ShardControl -ErrorAction SilentlyContinue))
    Invoke-Msi '/i' $Nuovo
    Test-Punto 'app chiusa dall''aggiornamento' (-not (Get-Process ShardControl -ErrorAction SilentlyContinue))
    Test-Installazione
    $voci = @(Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object DisplayName -eq 'Shard Control')
    Test-Punto 'una sola versione installata' ($voci.Count -eq 1) ($voci.DisplayVersion -join ', ')
    $Msi = $Nuovo
}

if (-not $Tieni) {
    Write-Host "`nDisinstallazione"
    Invoke-Msi '/x' $Msi
    Test-Punto 'servizio tolto' (-not (Get-Service ShardControl -ErrorAction SilentlyContinue))
    Test-Punto 'cartella del programma tolta' (-not (Test-Path $program))
    Test-Punto 'avvio all''accesso tolto' (-not (Get-ItemProperty $run).'Shard Control')
    Test-Punto 'voce nel menu Start tolta' (-not (Test-Path $link))
}
$persi = @($prima | Where-Object { -not (Test-Path (Join-Path $data $_)) })
Test-Punto 'storico e collegamento conservati' ($persi.Count -eq 0) ($persi -join ', ')
Write-Host $(if ($errori) { "`n$errori punti non riusciti" } else { "`nTutto a posto" })
exit $errori
