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

`assets/icon/`: `shardcontrol.svg` (originale), `shardcontrol-small.svg` (scudo più grande, per 16-32 px), `shardcontrol.ico` (16-256 px, usata dall'eseguibile dell'app nella barra e dall'installer), PNG da 256 e 512 px. L'interfaccia usa la copia in `src/ShardControl.Ui/public/favicon.svg`.

## Sviluppo su Ubuntu (dati di prova)

Fuori da Windows il servizio usa sempre il PC finto (`SampleMachine`): stessi controlli, stesse regole, dati di prova che cambiano con le correzioni e le scansioni.

```bash
# 1. servizio (ascolta su http://127.0.0.1:47821, dati in .shardcontrol-dev/)
cd src/ShardControl.Service && dotnet run

# 2. interfaccia con aggiornamento automatico (http://localhost:5173)
cd src/ShardControl.Ui && npm install && npm run dev
```

In sviluppo (`appsettings.Development.json`, `FakeGestioPro: true`) il servizio usa un **GestioPro finto in memoria** per provare il giro completo senza rete. Fuori dall'ambiente Development è ignorato.

| Prova | Cosa usare |
| --- | --- |
| Attivazione Pro (contratto) | `SHRD-TEST-PRO1` |
| Attivazione Pro (abbonamento) | `SHRD-TEST-ABBO` |
| Attivazione VIP | `SHRD-TEST-VIP1` |
| Area cliente, contratto attivo e assistenza in corso | `mbianchi` (o `m.bianchi@studiobianchi.it`) |
| Area cliente, contratto in scadenza / scaduto / nessuno | `lverdi` / `prossi` / `gneri` |

Password di tutti gli utenti di prova: `password`. Ticket e modifiche al profilo restano in memoria fino al riavvio del servizio.

Il proxy di Vite legge il token locale da `.shardcontrol-dev/ui-token` e lo aggiunge alle richieste `/api`.

```bash
dotnet test                              # test
cd src/ShardControl.Ui && npm run build  # compila l'interfaccia in src/ShardControl.Service/wwwroot
```

## Prova su Windows

1. `cd src/ShardControl.Ui && npm install && npm run build`
2. Servizio come processo, da un terminale **amministratore** (servono i diritti per WMI di Defender e per le correzioni):
   `cd src/ShardControl.Service && dotnet run --environment Production`
   In Production i dati vanno in `%ProgramData%\Shard\ShardControl` e i controlli sono quelli veri.
3. App nella barra: `cd src/ShardControl.Tray && dotnet run`

Per installarlo come servizio vero (passo dell'installer, ancora da fare):
`sc.exe create ShardControl binPath= "C:\...\ShardControl.Service.exe" start= auto` e poi `sc.exe start ShardControl`.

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
- correzioni con un clic e "Correggi tutto" con punteggio prima e dopo;
- scansioni rapida e completa con Defender;
- storico locale e grafico a 90 giorni;
- piani e attivazione con codice; segnale periodico e invio dei check-up a GestioPro (client pronto, endpoint ancora da fare in GestioPro);
- area cliente con le API del portale di GestioPro: accesso memorizzato sul PC, contratto, assistenza in corso, ticket (apertura e storico), storico assistenze, servizi attivi, prodotti consigliati, richiesta di rinnovo o stipula, profilo e password;
- app nella barra (da provare su Windows).

Da fare: endpoint in GestioPro, installer MSI con firma, integrazione con Backup Manager, endpoint del portale per storici e servizi attivi, rete, hardware e temperature, statistiche, eventi, assistenza tracciata (vedi analisi, requisiti R1-R68).
