# Raccoglie i dati della scansione approfondita. Sola lettura: non cambia niente e non riceve parametri.
# Scrive un JSON in ASCII, cosi' non dipende dalla codifica della console.
$ErrorActionPreference = 'SilentlyContinue'
$hosts = 'powershell', 'pwsh', 'cmd', 'wscript', 'cscript', 'mshta', 'rundll32', 'regsvr32'
$cache = @{}
$items = New-Object System.Collections.ArrayList
$counts = @{ autostart = 0; service = 0; driver = 0; task = 0 }

# Dal comando al file: virgolette, variabili, percorsi del kernel, percorsi con spazi
function Resolve-File([string]$command) {
    $c = [Environment]::ExpandEnvironmentVariables($command).Trim()
    $c = $c -replace '^\\\?\?\\', '' -replace '^\\?SystemRoot\\', "$env:SystemRoot\" -replace '^system32\\', "$env:SystemRoot\System32\"
    if ($c -match '^"([^"]+)"') { $c = $Matches[1] }
    elseif ($c -match '^(.+?\.(exe|sys|dll|com|scr|cmd|bat|vbs|js|ps1))(\s|,|$)') { $c = $Matches[1] }
    if (-not $c) { return $null }
    if (-not [IO.Path]::IsPathRooted($c)) {
        if (-not [IO.Path]::HasExtension($c)) { $c += '.exe' }
        $c = Join-Path "$env:SystemRoot\System32" $c
    }
    if ([IO.File]::Exists($c)) { $c } else { $null }
}

function Get-Signature([string]$path) {
    $key = $path.ToLowerInvariant()
    if (-not $cache.ContainsKey($key)) { $cache[$key] = [string](Get-AuthenticodeSignature -LiteralPath $path).Status }
    $cache[$key]
}

function Add-Item2([string]$kind, [string]$name, [string]$source, [string]$command) {
    $path = Resolve-File $command
    if (-not $path) { return }
    $counts[$kind]++
    $isHost = $hosts -contains [IO.Path]::GetFileNameWithoutExtension($path)
    if ($path -match '\.(cmd|bat|vbs|js|ps1)$' -or ($kind -eq 'autostart' -and $isHost)) {
        if ($kind -eq 'autostart') { [void]$items.Add(@{ kind = $kind; name = $name; source = $source; path = $path; command = $command; signature = 'Script' }) }
        return
    }
    $signature = Get-Signature $path
    if ($signature -eq 'Valid') { return }
    $twin = Join-Path "$env:SystemRoot\System32" ([IO.Path]::GetFileName($path))
    $fake = (-not $path.StartsWith("$env:SystemRoot\", 'OrdinalIgnoreCase')) -and [IO.File]::Exists($twin)
    # l'impronta serve a riconoscere i programmi di Shard, che non sono firmati
    $hash = if ($signature -eq 'NotSigned') { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash } else { $null }
    [void]$items.Add(@{ kind = $kind; name = $name; source = $source; path = $path; command = $command; signature = $signature; systemName = $fake; sha256 = $hash })
}

# voci spente dall'utente in Gestione attivita': il primo byte e' dispari
function Test-Disabled([string]$root, [string]$list, [string]$name) {
    $value = (Get-Item -LiteralPath "$root\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\$list").GetValue($name)
    $value -is [byte[]] -and ($value[0] -band 1) -eq 1
}

function Add-RunKey([string]$root, [string]$sub, [string]$list) {
    $key = Get-Item -LiteralPath "$root\$sub"
    if (-not $key) { return }
    foreach ($name in $key.GetValueNames()) {
        if (-not (Test-Disabled $root $list $name)) { Add-Item2 'autostart' $name 'chiave Run' ([string]$key.GetValue($name)) }
    }
}

$run = 'Software\Microsoft\Windows\CurrentVersion\Run'
$machine = 'Registry::HKEY_LOCAL_MACHINE'
Add-RunKey $machine $run 'Run'
Add-RunKey $machine 'Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run' 'Run32'
# il servizio gira come sistema: si guardano tutti gli utenti collegati
$users = Get-ChildItem 'Registry::HKEY_USERS' | Where-Object { $_.PSChildName -match '^S-1-(5-21|12-1)-[\d-]+$' }
foreach ($u in $users) { Add-RunKey "Registry::$($u.Name)" $run 'Run' }

$shell = New-Object -ComObject WScript.Shell
function Add-StartupFolder([string]$folder, [string]$root) {
    foreach ($f in Get-ChildItem -LiteralPath $folder -File -Force) {
        if ($f.Name -eq 'desktop.ini' -or (Test-Disabled $root 'StartupFolder' $f.Name)) { continue }
        $command = $f.FullName
        if ($f.Extension -eq '.lnk') { $command = $shell.CreateShortcut($f.FullName).TargetPath }
        if ($command) { Add-Item2 'autostart' $f.Name 'cartella Esecuzione automatica' ('"' + $command + '"') }
    }
}
Add-StartupFolder ([Environment]::GetFolderPath('CommonStartup')) $machine
foreach ($u in $users) {
    $startup = (Get-Item -LiteralPath "Registry::$($u.Name)\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders").GetValue('Startup')
    if ($startup) { Add-StartupFolder $startup "Registry::$($u.Name)" }
}

foreach ($s in Get-CimInstance Win32_Service | Where-Object { $_.StartMode -ne 'Disabled' }) {
    # i servizi di svchost sono in una DLL: e' quella che conta
    $dll = (Get-Item -LiteralPath "$machine\SYSTEM\CurrentControlSet\Services\$($s.Name)\Parameters").GetValue('ServiceDll')
    if ($dll) { Add-Item2 'service' $s.DisplayName 'servizio' ('"' + $dll + '"') } else { Add-Item2 'service' $s.DisplayName 'servizio' $s.PathName }
}
foreach ($d in Get-CimInstance Win32_SystemDriver | Where-Object { $_.State -eq 'Running' }) { Add-Item2 'driver' $d.DisplayName 'driver' $d.PathName }
foreach ($t in Get-ScheduledTask | Where-Object { $_.State -ne 'Disabled' }) {
    foreach ($a in $t.Actions | Where-Object { $_.Execute }) { Add-Item2 'task' $t.TaskName 'attivita pianificata' ('"' + $a.Execute.Trim('"') + '"') }
}

$ports = @(Get-NetTCPConnection -State Listen | Where-Object { $_.LocalAddress -notmatch '^(127\.|::1$)' } | ForEach-Object {
    @{ port = [int]$_.LocalPort; process = [string](Get-Process -Id $_.OwningProcess).Name }
})

$smb = Get-SmbServerConfiguration
$ts = "$machine\SYSTEM\CurrentControlSet\Control\Terminal Server"
$deny = (Get-Item -LiteralPath $ts).GetValue('fDenyTSConnections')
$nla = (Get-Item -LiteralPath "$ts\WinStations\RDP-Tcp").GetValue('UserAuthentication')

$result = @{
    counts = $counts
    items = @($items)
    ports = $ports
    smb1 = $(if ($smb) { [bool]$smb.EnableSMB1Protocol } else { $null })
    remoteDesktop = $(if ($null -ne $deny) { $deny -eq 0 } else { $null })
    remoteDesktopNla = $(if ($null -ne $nla) { $nla -eq 1 } else { $null })
}
$json = ConvertTo-Json $result -Depth 4 -Compress
[regex]::Replace($json, '[^\x20-\x7e]', { param($m) '\u{0:x4}' -f [int][char]$m.Value })
