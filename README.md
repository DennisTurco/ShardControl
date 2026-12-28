# Shard Control

App Windows di sicurezza di Shard: check-up con lo **Shard Score**, scansioni con Microsoft Defender, correzioni con un clic. Tre livelli: **Base** gratuita per tutti, **Pro** (abbonamento oppure incluso nel contratto di assistenza), **VIP** (da valutare). I clienti Shard sono collegati a GestioPro, che contiene il database e la gestione.

Analisi e decisioni nel vault: `Progetti/Shard/Analisi/Analisi Shard Control prodotto autonomo.md`. Grafica: `Progetti/Shard/Comune/Shard Design System.html` (variante *espressiva*).

## Struttura

| Progetto | Cosa fa |
| --- | --- |
| `src/ShardControl.Contracts` | Tipi condivisi: check-up, scansioni, livelli, contratto con le API di GestioPro |
| `src/ShardControl.Checks` | Controlli del PC. `Windows/` legge WMI, registro e Windows Update; `Sample/` è un PC finto per sviluppare fuori da Windows. Le regole (`CheckEvaluator`, `ScoreCalculator`, `WindowsSupportRule`) sono pure e testate |
| `src/ShardControl.Service` | Servizio Windows (in sviluppo: processo normale). Check-up periodico, storico SQLite, API locali su `127.0.0.1:47821`, collegamento a GestioPro. Serve anche l'interfaccia compilata (`wwwroot`) |
| `src/ShardControl.Ui` | Interfaccia React + TypeScript + Vite |
| `src/ShardControl.Tray` | App nella barra di Windows (WinForms + WebView2): icona con lo stato, finestra con l'interfaccia. Solo Windows |
| `tests/ShardControl.Tests` | Test xUnit: regole, storico, client di GestioPro, API locali |

```
Interfaccia (WebView2) ──/api──► Servizio (LocalSystem, 127.0.0.1) ──HTTPS──► API di GestioPro ──► database di GestioPro
        ▲  token locale aggiunto                │
        └── dall'app nella barra                └── WMI / registro / Windows Update / PowerShell (comandi fissi)
```

## Icona

`assets/icon/`: `shardcontrol.svg` (originale: scudo blu con il simbolo di Shard, senza sfondo), `shardcontrol.ico` (16-256 px, usata dall'eseguibile dell'app nella barra e dall'installer), PNG da 256 e 512 px. L'interfaccia usa la copia in `src/ShardControl.Ui/public/favicon.svg`.

## Sviluppo su Ubuntu (dati di prova)

Fuori da Windows il servizio usa sempre il PC finto (`SampleMachine`): stessi controlli, stesse regole, dati di prova che cambiano con le correzioni e le scansioni.

```bash
# 1. servizio (ascolta su http://127.0.0.1:47821, dati in .shardcontrol-dev/)
cd src/ShardControl.Service && dotnet run

# 2. interfaccia con aggiornamento automatico (http://localhost:5173)
cd src/ShardControl.Ui && npm install && npm run dev
```

In sviluppo il servizio parla con **GestioPro in locale** (`http://localhost:5164`, in `appsettings.Development.json`), che usa il database Docker di GestioPro:

```bash
# nel repo di GestioPro
docker compose up -d db
dotnet ef database update --project GestioPro.Infrastructure --startup-project GestioPro.Api
dotnet run scripts/seed-shard-control-dev.cs          # dati di prova (si può rilanciare: rigenera anche i codici)
dotnet run --project GestioPro.Api --launch-profile http
```

Codici di attivazione creati dallo script: `SHRD-TEST-BIA1` e `SHRD-TEST-BIA2` (Studio Bianchi, Pro col contratto), `SHRD-TEST-VER1` (contratto in scadenza), `SHRD-TEST-ROS1` (Pro con abbonamento), `SHRD-TEST-NER1` (Base). Area cliente: `mbianchi`, `lverdi`, `prossi`, `gneri`, password `password`.

Senza GestioPro acceso si usa il **GestioPro finto in memoria**: `dotnet run --launch-profile FakeGestioPro` (solo ambiente Development, altrove è ignorato).

| Prova | Cosa usare |
| --- | --- |
| Attivazione Pro (contratto, finto) | `SHRD-TEST-PRO1` |
| Attivazione Pro (abbonamento) | `SHRD-TEST-ABBO` |
| Attivazione VIP | `SHRD-TEST-VIP1` |
| Area cliente, contratto attivo e assistenza in corso (finto) | `mbianchi` (o `m.bianchi@studiobianchi.it`) |
| Area cliente, contratto in scadenza / scaduto / nessuno | `lverdi` / `prossi` / `gneri` |

Password di tutti gli utenti di prova: `password`. Ticket e modifiche al profilo restano in memoria fino al riavvio del servizio.

Il proxy di Vite legge il token locale da `.shardcontrol-dev/ui-token` e lo aggiunge alle richieste `/api`.

```bash
dotnet test                              # test
cd src/ShardControl.Ui && npm run build  # compila l'interfaccia in src/ShardControl.Service/wwwroot
```

## Prova su Windows

Il servizio va **pubblicato**: avviato con `dotnet run`, la pagina può rispondere 404 perché non trova l'interfaccia.

Prima di ricompilare, chiudere l'app nella barra e fermare il servizio (`Ctrl+C`).

Da un PowerShell **amministratore** (servono i diritti per WMI di Defender e per le correzioni), partendo dalla radice del repo:

```powershell
# 1. interfaccia (finisce in src\ShardControl.Service\wwwroot)
cd src\ShardControl.Ui
npm install
npm run build

# 2. pubblicazione e avvio del servizio
cd ..\ShardControl.Service
dotnet publish -c Release -o C:\ShardControlTest
cd C:\ShardControlTest
$env:DOTNET_ENVIRONMENT="Production"
$env:ASPNETCORE_ENVIRONMENT="Production"
.\ShardControl.Service.exe
```

In un secondo terminale, dalla radice del repo, l'app nella barra:

```powershell
cd src\ShardControl.Tray
dotnet run
```

In Production i dati vanno in `%ProgramData%\Shard\ShardControl` e i controlli sono quelli veri. L'interfaccia va aperta dall'app nella barra: nel browser manca il token locale.

## Installer

Un MSI per tutti gli utenti del PC, con .NET incluso: servizio Windows `ShardControl` (LocalSystem, parte con il PC) e app nella barra all'accesso. Solo su Windows a 64 bit; WiX si scarica da solo da NuGet.

```powershell
.\installer\build.ps1 -GestioProUrl https://api.shardpc.it   # crea installer\dist\ShardControl-<versione>-Setup.msi
```

| Operazione | Comando (da amministratore) |
| --- | --- |
| Installare o aggiornare senza finestre | `msiexec /i ShardControl-0.1.0-Setup.msi /qn /norestart` |
| Disinstallare, tenendo storico e collegamento | `msiexec /x ShardControl-0.1.0-Setup.msi /qn` |
| Disinstallare togliendo anche i dati | `msiexec /x ShardControl-0.1.0-Setup.msi /qn RIMUOVIDATI=1` |

- La versione è in `Directory.Build.props`: va alzata a ogni rilascio.
- Con doppio clic l'app si apre a fine installazione; in quella silenziosa parte al prossimo accesso.
- `installer\prova.ps1`, da amministratore, installa, controlla, aggiorna e disinstalla.
- L'MSI non è firmato: Windows avvisa che l'autore è sconosciuto.

## Configurazione (`appsettings.json`, sezione `ShardControl`)

| Chiave | Predefinito | Note |
| --- | --- | --- |
| `Port` | 47821 | Solo 127.0.0.1 |
| `DataDirectory` | vuoto | Vuoto = `%ProgramData%\Shard\ShardControl` (Windows) o `~/.local/share/ShardControl` |
| `UseSampleData` | false | Forzato a vero fuori da Windows |
| `GestioProBaseUrl` | vuoto | Vuoto = solo versione Base, l'attivazione risponde "non configurato" |
| `FakeGestioPro` | false | Solo sviluppo: GestioPro finto in memoria. Ignorato fuori da Development |
| `CheckupIntervalHours` | 4 | |
| `HeartbeatIntervalMinutes` | 15 | Solo PC attivati |
| `HistoryMonths` | 13 | Storico conservato sul PC |

## Sicurezza

- Le API locali ascoltano solo su `127.0.0.1` e chiedono l'intestazione `X-ShardControl-Token`. Il token cambia a ogni avvio ed è nel file `ui-token` della cartella dei dati. L'app nella barra lo aggiunge alle richieste di WebView2, quindi la pagina non lo vede mai.
- Le correzioni sono un **elenco chiuso** nel codice (`WindowsFixService`): nessun comando arriva da fuori, nemmeno da GestioPro.
- Il token del PC verso GestioPro è cifrato con DPAPI (macchina). Fuori da Windows non è cifrato: solo per sviluppo.
- L'app non accede mai al database di GestioPro: usa solo le sue API (`docs/gestiopro-api.md`).

## Cosa c'è e cosa manca

Fatto (fase 1, parte principale):
- check-up con 11 controlli (antivirus, minacce, firewall, aggiornamenti, scudo anti-ransomware, scansione completa, disco, UAC, SMBv1, supporto di Windows, backup) e Shard Score;
- backup di Backup Manager: il servizio cerca il suo database SQLite nei profili degli utenti e ne legge una **copia** temporanea (mai l'originale). Un backup automatico in ritardo di 2 giorni, in pausa per abbonamento scaduto o fermo perché il programma è chiuso toglie 10 punti; chi non usa Backup Manager non perde punti. I nomi dei backup non riusciti compaiono nel check-up, quindi sui PC collegati arrivano anche a GestioPro (i percorsi no). Se in Backup Manager cambiano percorso o tabelle va aggiornato `BackupManagerReader`;
- la scansione approfondita non segnala i programmi di Shard senza firma (Backup Manager, RemindMe, DailyPill, GestioPro): li riconosce dall'impronta SHA-256 in `ShardPrograms`. **A ogni loro rilascio va aggiunta l'impronta nuova**, altrimenti tornano tra quelli da controllare;
- correzioni con un clic e "Correggi tutto" con punteggio prima e dopo;
- scansioni rapida e completa con Defender;
- storico locale e grafico a 90 giorni;
- piani e attivazione con codice; segnale periodico e invio dei check-up a GestioPro (endpoint fatti in GestioPro, provati col database Docker);
- statistiche dei 12 mesi (Shard Score, minacce, spazio sul disco con la data in cui sarà pieno, tempo di avvio, energia stimata), dai dati che il PC registra ogni 15 minuti;
- hardware (inventario da WMI e registro) e salute (carico, memoria, temperature leggibili, schermate blu, spegnimenti improvvisi, crash, avvio dal registro eventi; grafico della CPU a 7 giorni per Pro e VIP);
- eventi: minacce di Defender, correzioni, scansioni, spegnimenti improvvisi, cali dello score, emergenze, con i passaggi;
- pulsante di emergenza: avvisa Shard (PC collegati), disattiva le schede di rete fisiche, avvia una scansione rapida; "Ricollega la rete" riattiva solo quelle;
- area cliente con le API del portale di GestioPro: accesso memorizzato sul PC, contratto, assistenza in corso, ticket (apertura e storico), storico assistenze, servizi attivi, prodotti consigliati, richiesta di rinnovo o stipula, profilo e password;
- app nella barra (da provare su Windows).

Da fare: temperatura vera della CPU (driver) e della GPU, risparmio in euro e confronto con gli altri PC (servono dati da GestioPro), spegnimento programmato di notte; sezione *Sicurezza* e allarmi nell'interfaccia di GestioPro, installer MSI con firma, rete, hardware e temperature, statistiche, eventi, assistenza tracciata (vedi analisi, requisiti R1-R68).
