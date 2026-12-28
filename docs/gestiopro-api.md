# API di GestioPro per Shard Control

> Fatte in GestioPro il 27/12/2026: `ShardControlDevicesController` (dispositivi), `ShardControlController` (codici e PC, per Shard), `ShardControlService` (regola del livello), tabelle `shard_*`, nuovi endpoint del portale. Dati di prova: `scripts/seed-shard-control-dev.cs` nel repo di GestioPro.

Shard Control usa il database di GestioPro **solo tramite queste API**. I tipi esatti sono in `src/ShardControl.Contracts/GestioProApi.cs` e `Checkup.cs`. JSON in camelCase, enum come stringhe camelCase (`"pro"`, `"assistanceContract"`).

Base: `{GestioProBaseUrl}/api/v1/shard-control/devices/`

## Autenticazione

- `activate` è anonimo: lo protegge il codice di attivazione (monouso, scade in 30 giorni, generato da Shard in GestioPro).
- Le altre chiamate usano l'intestazione `Authorization: Device <token>`. Il token è restituito dall'attivazione; in GestioPro si salva solo l'hash.
- Token revocato o non valido → `401`. L'app torna alla versione Base e tiene lo storico locale.

## Endpoint

### `POST activate`

```json
{ "code": "SHRD-7KQ2-M9XA", "hostname": "PC-RECEPTION", "osDescription": "Windows 11 Pro 25H2", "appVersion": "0.1.0" }
```

`200`:

```json
{ "deviceId": "…", "token": "…", "customerName": "Studio Bianchi", "tier": "pro", "planSource": "assistanceContract", "planUntil": "2027-12-31T00:00:00Z" }
```

Errori: `400`, `404`, `409` o `410` per un codice non valido, già usato o scaduto. L'app mostra: "Codice non valido, già usato o scaduto".

### `POST heartbeat` (ogni 15 minuti)

```json
{ "appVersion": "0.1.0", "lastScore": 85 }
```

`200`: `{ "tier": "pro", "planSource": "assistanceContract", "planUntil": "…", "customerName": "Studio Bianchi", "warrantyUntil": "2028-08-14", "warrantyProvider": "Shard" }`. Aggiorna `LastSeenAt` del dispositivo.

La garanzia la inserisce Shard a mano in GestioPro (Windows non la conosce): `warrantyUntil` è `null` se non si sa, `warrantyProvider` è `null` per il produttore o `"Shard"` per un PC assemblato da Shard. L'app la mostra nella pagina Hardware.

### `POST emergency` (pulsante di emergenza)

```json
{ "lastScore": 41, "note": null }
```

Mandato **prima** di scollegare il PC dalla rete, con 10 secondi al massimo. GestioPro crea una notifica (con email) per tutti gli Admin e gli Operator: cliente, nome del PC, Shard Score. Nessun ticket automatico. Risposta `204`.

### `POST checkups` (a ogni check-up, solo Pro e VIP)

Corpo: `CheckupReport` (data, nome del PC, Windows, score, elenco dei controlli con id, stato, dettaglio, punti). Risposta `204`.

### `GET stats` (solo Pro e VIP, l'app la tiene un'ora)

```json
{ "assistance": { "interventions": 4, "minutes": 125, "hourlyRate": 40 },
  "comparison": { "deviceScore": 85, "averageScore": 71, "betterThanPercent": 58, "devices": 24 } }
```

- `assistance`: interventi chiusi negli ultimi 12 mesi **mentre un contratto era attivo**, per tutto il cliente. `null` senza contratto attivo. Un intervento più lungo di 10 ore (cronometro dimenticato) conta come numero ma non come tempo. `hourlyRate` è l'impostazione `ShardHourlyRate` di GestioPro (IVA esclusa), `null` se vuota: l'app mostra solo le ore.
- `comparison`: media anonima dei PC degli **altri** clienti visti negli ultimi 30 giorni. `null` con meno di 5 PC o meno di 3 clienti, perché la media rivelerebbe il punteggio di qualcuno.
- `204` per la versione Base; `404` da un GestioPro precedente: l'app dice che i dati non sono disponibili.

## Per Shard (Admin e Operator, token JWT di GestioPro)

- `POST /api/v1/shard-control/codes` `{ customerId, validDays? }` → `{ code, customerId, expiresAt }`: codice monouso, 30 giorni se non indicato.
- `GET /api/v1/shard-control/devices`: tutti i PC collegati con ultimo segnale, ultimo score e livello.
- `POST /api/v1/shard-control/devices/{id}/revoke`: al segnale successivo il PC torna Base.
- `PUT /api/v1/shard-control/devices/{id}/warranty` `{ warrantyUntil, warrantyProvider }`: garanzia del PC, `204`.

## Regola del livello (in GestioPro)

- **Pro** se il cliente ha un abbonamento Shard Control attivo (`planSource = subscription`) **oppure** un contratto di assistenza attivo (`planSource = assistanceContract`).
- **VIP** se ha l'abbonamento VIP (se approvato).
- L'abbonamento è la tabella `shard_subscriptions` (cliente, livello, inizio, fine); ha la precedenza sul contratto.
- Altrimenti **Base**: il heartbeat risponde `tier = base` e l'app smette di inviare i check-up.

## Tabelle (in GestioPro)

- `shard_devices`: Id, CustomerId, Hostname, OsDescription, AppVersion, TokenHash (SHA-256), ActivatedAt, LastSeenAt, LastScore, Revoked
- `shard_activation_codes`: Code, CustomerId, CreatedAt, ExpiresAt, UsedByDeviceId, UsedAt
- `shard_checkups`: Id, DeviceId, CreatedAt, Score, Report (`jsonb`)
- `shard_subscriptions`: Id, CustomerId, Tier, StartDate, EndDate
- Da fare: `Alerts` (Id, DeviceId, Type, Severity, OpenedAt, ResolvedAt, TicketOpenedAt; il ticket lo apre sempre un operatore) e la sezione *Sicurezza* nell'interfaccia di GestioPro

La sezione *Sicurezza* di GestioPro (PC e allarmi, clienti, andamento, parco PC, documenti, scadenze, codici) legge queste tabelle.

# Area cliente

L'area cliente di Shard Control usa le **API del portale clienti già esistenti** in GestioPro (ruolo `Customer`), con il token JWT dell'utente (`Authorization: Bearer`). Il servizio salva il token sul PC (`portal.json`, protetto con DPAPI come quello del PC) e lo cancella al primo `401`. Tipi in `src/ShardControl.Contracts/Portal.cs`. Qui gli enum sono **numeri**, come nel frontend di GestioPro.

## Già presenti in GestioPro

| Chiamata | Uso |
| --- | --- |
| `POST /api/v1/auth/login` `{ username, password }` | accesso (username o email); `401 { message }` se errate. L'app accetta solo `userRole = 3` (Customer) |
| `GET /api/v1/users/logout` | uscita |
| `GET /api/v1/portal/dashboard` | nome, azienda, contratto, ticket aperti, assistenza in corso, prodotti consigliati |
| `POST /api/v1/portal/tickets` `{ summary, description, ticketUrgency }` | apri un ticket (categoria in `summary`, max 50; descrizione max 1000; urgenza 1-4) |
| `POST /api/v1/portal/contract-request` | richiesta di rinnovo o stipula (`204`) |
| `PUT /api/v1/users/{id}` `{ username, email, name, surname, emailNotificationsEnabled }` | profilo e notifiche |
| `PUT /api/v1/users/{id}/change-password` `{ oldPassword, newPassword }` | password |

## Aggiunti il 27/12/2026 (se un GestioPro vecchio risponde `404`, l'app mostra "non ancora disponibile")

| Chiamata | Risposta |
| --- | --- |
| `GET /api/v1/portal/tickets` | tutti i ticket del cliente: `[{ id, summary, ticketStatus, ticketUrgency, creationDate }]`, i più recenti prima |
| `GET /api/v1/portal/interventions` | storico assistenze: `[{ id, startDate, endDate, ticketId, description }]`; `description` è la categoria del ticket collegato, mai le note interne dell'operatore |
| `GET /api/v1/portal/services` | servizi attivi: `[{ name, detail }]`: contratti non scaduti e Shard Control (livello e numero di PC) |

## Punto aperto

Il JWT del portale scade dopo 24 ore e non c'è un refresh: l'accesso "memorizzato sul PC" dura quindi un giorno. Per tenerlo davvero serve in GestioPro un token di lunga durata legato al PC (es. emesso al login con `deviceId`, revocabile) o un refresh token.
