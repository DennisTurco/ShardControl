## come faccio a passare il mio DB di test che gira su docker su un altro pc, in questo caso windows per evitare di rifarlo?

Il modo più semplice è un dump con `pg_dump` sul PC Windows e un ripristino con `pg_restore` qui su Ubuntu. Su entrambi i PC usi lo stesso `docker-compose.yml` di GestioPro: container `postgres-gestiopro`, utente `sa`, database `gestiopro`, Postgres 18.

**1. Sul PC Windows (PowerShell, nella cartella di GestioPro)**

```powershell
docker exec postgres-gestiopro pg_dump -U sa -d gestiopro -Fc -f /tmp/gestiopro.dump
docker cp postgres-gestiopro:/tmp/gestiopro.dump .\gestiopro.dump
```

Il dump va creato dentro il container e poi copiato fuori con `docker cp`. Non usare `docker exec ... > file.dump`: PowerShell cambia la codifica dell'output e il file binario si rovina.

**2. Porta il file su questo PC**

Puoi metterlo nella cartella Dropbox, usare una chiavetta o `scp`.

**3. Qui su Ubuntu (nella cartella di GestioPro)**

```bash
docker compose up -d db
docker cp gestiopro.dump postgres-gestiopro:/tmp/
docker exec postgres-gestiopro pg_restore -U sa -d gestiopro --clean --if-exists --no-owner /tmp/gestiopro.dump
```

`--clean --if-exists` cancella le tabelle già presenti prima di ricaricarle. Se qui hai dati che vuoi tenere, salvali prima con lo stesso `pg_dump`. Poi avvia GestioPro come al solito: la stringa di connessione (`127.0.0.1:5332`) resta valida.

**In alternativa, senza copiare niente**

Puoi far usare a GestioPro direttamente il database sul PC Windows. Basta cambiare in `appsettings.Development.json` `Host=127.0.0.1` con l'IP del PC Windows, ad esempio `Host=192.168.1.50;Port=5332;...`. Sul PC Windows però devi aprire la porta 5332 nel firewall, e il database sarà condiviso: quello che modifichi da qui cambia anche lì.
