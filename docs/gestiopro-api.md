# API da aggiungere a GestioPro per Shard Control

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

`200`: `{ "tier": "pro", "planSource": "assistanceContract", "planUntil": "…", "customerName": "Studio Bianchi" }`. Aggiorna `LastSeenAt` del dispositivo.

### `POST checkups` (a ogni check-up, solo Pro e VIP)

Corpo: `CheckupReport` (data, nome del PC, Windows, score, elenco dei controlli con id, stato, dettaglio, punti). Risposta `204`.

## Regola del livello (in GestioPro)

- **Pro** se il cliente ha un abbonamento Shard Control attivo (`planSource = subscription`) **oppure** un contratto di assistenza attivo (`planSource = assistanceContract`).
- **VIP** se ha l'abbonamento VIP (se approvato).
- Altrimenti **Base**: il heartbeat risponde `tier = base` e l'app smette di inviare i check-up.

## Tabelle suggerite (schema separato, es. `shard_control`)

- `Devices`: Id, CustomerId, Hostname, OsDescription, AppVersion, TokenHash, ActivatedAt, LastSeenAt, LastScore, Revoked
- `ActivationCodes`: Code, CustomerId, CreatedAt, ExpiresAt, UsedByDeviceId
- `Checkups`: Id, DeviceId, CreatedAt, Score, Report (`jsonb`)
- `Alerts`: Id, DeviceId, Type, Severity, OpenedAt, ResolvedAt, TicketOpenedAt (il ticket lo apre sempre un operatore)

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

## Da aggiungere (l'app mostra "non ancora disponibile" finché rispondono `404`)

| Chiamata | Risposta |
| --- | --- |
| `GET /api/v1/portal/tickets` | tutti i ticket del cliente: `[{ id, summary, ticketStatus, ticketUrgency, creationDate }]`, i più recenti prima |
| `GET /api/v1/portal/interventions` | storico assistenze: `[{ id, startDate, endDate, ticketId, description }]` |
| `GET /api/v1/portal/services` | servizi attivi: `[{ name, detail }]` (es. contratto, pacchetto del sito, licenze Backup Manager) |

## Punto aperto

Il JWT del portale scade dopo 24 ore e non c'è un refresh: l'accesso "memorizzato sul PC" dura quindi un giorno. Per tenerlo davvero serve in GestioPro un token di lunga durata legato al PC (es. emesso al login con `deviceId`, revocabile) o un refresh token.
