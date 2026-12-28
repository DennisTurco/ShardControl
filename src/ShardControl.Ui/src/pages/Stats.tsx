import { useEffect, useState } from 'react'
import { api, type AppStatus, type ShardStats, type StatsReport } from '../api'
import { BarChart, LineChart, ProLock, monthLabel } from '../components/Charts'
import { ShardLoader, ShardSymbol } from '../components/Icons'
import { scoreColor } from '../components/ui'

const fmtMonth = (iso: string) => new Date(`${iso}T00:00:00`).toLocaleDateString('it-IT', { month: 'long', year: 'numeric' })

const euro = (v: number) => `${Math.round(v).toLocaleString('it-IT', { useGrouping: 'always' } as Intl.NumberFormatOptions)} €`
const hours = (minutes: number) => {
  const h = Math.floor(minutes / 60), m = minutes % 60
  return [h ? `${h} h` : '', m || !h ? `${m} min` : ''].filter(Boolean).join(' ')
}

/** Interventi coperti dal contratto per la tariffa di Shard: due numeri registrati in GestioPro, nessuna stima. */
function Assistance({ data }: { data: ShardStats['assistance'] }) {
  const value = data?.hourlyRate != null && data.minutes > 0 ? (data.minutes / 60) * data.hourlyRate : null
  return (
    <div className="chart-box save" style={{ marginTop: 14 }}>
      <div>
        <div className="eyebrow ok">Assistenza inclusa nel tuo contratto · 12 mesi</div>
        <div className="save-row"><span>Interventi di Shard<small>per tutti i PC collegati al tuo contratto</small></span><b>{data?.interventions ?? '—'}</b></div>
        <div className="save-row"><span>Tempo di assistenza</span><b>{data ? hours(data.minutes) : '—'}</b></div>
        {(!data || data.hourlyRate != null) && <div className="save-row"><span>Tariffa oraria di Shard<small>IVA esclusa</small></span><b>{data ? `${data.hourlyRate!.toLocaleString('it-IT')} €/h` : '—'}</b></div>}
      </div>
      <div className="save-side">
        <div className="save-cap">{value != null ? 'Valore degli interventi' : 'Tempo dedicato a te'}</div>
        <div className="save-tot">{value != null ? euro(value) : data ? hours(data.minutes) : '— €'}</div>
        <div className="muted" style={{ fontSize: 12.5, marginTop: 8 }}>{data?.interventions === 0 ? 'Nessun intervento necessario finora.' : 'Già compresi nel contratto di assistenza.'}</div>
      </div>
    </div>
  )
}

function Comparison({ data, waiting }: { data: ShardStats['comparison']; waiting?: string }) {
  return (
    <div className="chart-box" style={{ marginTop: 14 }}>
      <div className="ch"><div className="eyebrow">Confronto</div><span className="muted" style={{ fontSize: 12 }}>Shard Score di oggi</span></div>
      {waiting ? <p className="muted note">{waiting}</p> : <>
        <div className="bench">
          <div><span>Il tuo PC</span><i><em style={{ width: `${data?.deviceScore ?? 0}%` }} /></i><b>{data?.deviceScore ?? '—'}</b></div>
          <div><span>PC degli altri clienti</span><i><em style={{ width: `${data?.averageScore ?? 0}%`, opacity: .6 }} /></i><b>{data?.averageScore ?? '—'}</b></div>
        </div>
        <p className="muted note" style={{ marginTop: 14 }}>{data && data.betterThanPercent > 0 && <>Il tuo PC è più protetto del <b className="ok">{data.betterThanPercent}%</b> dei PC degli altri clienti di Shard. </>}
          Media anonima{data ? ` di ${data.devices} PC` : ''}: nessun dato di altri clienti è visibile.</p>
      </>}
    </div>
  )
}

export default function Stats({ status, goPlans }: { status: AppStatus; goPlans: () => void }) {
  const [s, setS] = useState<StatsReport | null>(null)
  const [error, setError] = useState<string | null>(null)
  // undefined: in arrivo; null: Shard non risponde (o non ha ancora questa funzione)
  const [shard, setShard] = useState<ShardStats | null | undefined>(undefined)
  const isPro = status.tier !== 'base'
  useEffect(() => { api.stats().then(setS).catch(e => setError((e as Error).message)) }, [])
  useEffect(() => { if (isPro) api.shardStats().then(setShard).catch(() => setShard(null)) }, [isPro])

  if (error) return <div className="page"><div className="error">{error}</div></div>
  if (!s) return <div className="page muted" style={{ display: 'flex', gap: 10, alignItems: 'center' }}><ShardLoader /> Caricamento…</div>

  const labels = s.scoreByMonth.map(m => monthLabel(m.month))
  const short = s.scoreByMonth.map(m => monthLabel(m.month, true))
  const score = s.currentScore ?? 0
  const threats = s.threatsBlocked
  const diskVals = s.diskUsedGbByMonth.map(m => m.value)
  const lastDisk = [...diskVals].reverse().find(v => v !== null) ?? null
  const boots = s.bootSecondsByMonth.map(m => m.value)
  const lastBoot = [...boots].reverse().find(v => v !== null) ?? null
  const firstBoot = boots.find(v => v !== null) ?? null
  const energy = s.energyKwhByMonth.map(m => m.value)
  const lastEnergy = [...energy].reverse().find(v => v !== null) ?? null
  // previsione del disco: dalla stima della data in cui sarà pieno
  let projection: number[] | undefined
  if (s.diskFullEstimate && lastDisk !== null && s.diskTotalGb) {
    const months = Math.max(1, Math.round((new Date(s.diskFullEstimate).getTime() - Date.now()) / (30.4 * 864e5)))
    if (months <= 24) projection = Array.from({ length: months }, (_, k) => Math.round(lastDisk + ((s.diskTotalGb! - lastDisk) * (k + 1)) / months))
  }
  const diskLabels = [...labels, ...(projection ?? []).map(() => '')].map((l, i) => (i % 2 ? '' : l))

  const headline = threats > 0
    ? `${threats === 1 ? 'Una minaccia fermata' : `${threats} minacce fermate`} da Microsoft Defender${s.scoreChange > 0 ? `, e il tuo PC è migliorato di ${s.scoreChange} punti` : ''}.`
    : s.scoreChange > 0 ? `Il tuo PC è migliorato di ${s.scoreChange} punti.` : 'Il tuo PC sotto controllo, mese per mese.'

  return (
    <div className="page">
      <div className="ph"><div><div className="eyebrow">Il tuo PC in numeri</div><h2>Statistiche</h2></div>
        {s.isSampleData && <span className="sample-note">Dati di prova</span>}</div>

      <div className="year">
        <svg className="wm" viewBox="0 0 622 660" fill="#45aaf2"><path d="M622 0 498.5 210 270 323.5 500.5 263 548 240.5 460 475.5 0 660 123.5 449.5 368 328.5 137.5 389 73.5 419.5 161.5 184.5Z" /></svg>
        <div className="eyebrow">Gli ultimi 12 mesi {isPro ? 'con Shard' : 'con Shard Control'}</div>
        <h3>{headline}</h3>
        <div className="nums">
          <div><b>{threats}</b><span>minacce bloccate</span></div>
          <div><b style={{ color: s.scoreChange >= 0 ? 'var(--ok)' : 'var(--crit)' }}>{s.scoreChange > 0 ? '+' : ''}{s.scoreChange}</b><span>punti di Score</span></div>
          <div><b>{s.checkups}</b><span>check-up</span></div>
          <div><b>{s.fixesApplied}</b><span>correzioni</span></div>
          <div><b>{s.scans}</b><span>scansioni</span></div>
        </div>
      </div>

      {!isPro
        ? <ProLock locked text="Quanto vale l'assistenza inclusa nel contratto" onUnlock={goPlans}><Assistance data={null} /></ProLock>
        : shard?.assistance && <Assistance data={shard.assistance} />}

      <div className="g2c">
        <div className="chart-box"><div className="ch"><div className="eyebrow">Shard Score · 12 mesi</div><span className="big" style={{ color: scoreColor(score) }}>{s.currentScore ?? '—'}</span></div>
          <LineChart id="score" values={s.scoreByMonth.map(m => m.value)} labels={labels} min={0} max={100} />
          <p className="muted note">Media dei check-up di ogni mese.</p></div>
        <div className="chart-box"><div className="ch"><div className="eyebrow">Minacce bloccate</div><span className="big">{threats}</span></div>
          <BarChart values={s.threatsByMonth.map(m => m.value)} labels={short} color="#ff4d5e" />
          <p className="muted note">{threats > 0 ? 'Bloccate da Microsoft Defender prima che arrivassero ai tuoi file.' : 'Nessuna minaccia negli ultimi 12 mesi.'}</p></div>
      </div>

      <div className="g2c even">
        <div className="chart-box"><div className="ch"><div className="eyebrow">Spazio sul disco</div><span className="big">{lastDisk ?? '—'} <small className="muted">/ {s.diskTotalGb ?? '—'} GB</small></span></div>
          <LineChart id="disk" values={diskVals} labels={diskLabels} min={0} max={Math.ceil((s.diskTotalGb ?? 500) / 100) * 100} unit="" projection={projection} />
          <p className="muted note">{s.diskFullEstimate
            ? <>Al ritmo attuale il disco sarà pieno verso <b style={{ color: 'var(--warn)' }}>{fmtMonth(s.diskFullEstimate)}</b>{projection ? ' (linea tratteggiata)' : ''}.</>
            : 'Lo spazio usato non cresce abbastanza da riempire il disco nei prossimi anni.'}</p></div>
        <div className="chart-box"><div className="ch"><div className="eyebrow">Avvio di Windows</div><span className="big">{lastBoot ?? '—'} s</span></div>
          <BarChart values={boots} labels={short} />
          <p className="muted note">{firstBoot !== null && lastBoot !== null && firstBoot - lastBoot >= 5 ? `Da ${firstBoot} a ${lastBoot} secondi in un anno.` : 'Tempo medio dall\'accensione al desktop, mese per mese.'}</p></div>
      </div>

      <div className="chart-box" style={{ marginTop: 14 }}>
        <div className="ch"><div className="eyebrow">Energia · consumo stimato del PC</div><span className="big">{lastEnergy !== null ? String(lastEnergy).replace('.', ',') : '—'} <small className="muted">kWh questo mese</small></span></div>
        <div className="g2c" style={{ marginTop: 0, alignItems: 'center' }}>
          <BarChart values={energy} labels={short} color="#ffa31a" decimals={0} height={170} />
          <div>
            {s.onHoursPerDay !== null && <div style={{ fontSize: 13.5 }}>Il PC resta acceso in media <b>{String(s.onHoursPerDay).replace('.', ',')} ore al giorno</b>.</div>}
            {s.onHoursPerDay !== null && s.onHoursPerDay > 14 && <div className="muted" style={{ fontSize: 13, marginTop: 8 }}>Spegnerlo di notte quando nessuno lo usa farebbe risparmiare circa <b className="ok">{Math.round((s.onHoursPerDay - 10) * 365 * 0.04 * 0.3)} € l'anno</b>.</div>}
            <div className="muted" style={{ fontSize: 11.5, marginTop: 8 }}>Stima: PC fisso circa 40 W da acceso, energia a 0,30 €/kWh. Le ore di accensione le conta Shard Control.</div>
          </div>
        </div>
      </div>
      {!isPro
        ? <ProLock locked text="Confronta il tuo PC con quelli seguiti da Shard" onUnlock={goPlans}><Comparison data={null} /></ProLock>
        : shard !== undefined && <Comparison data={shard?.comparison ?? null} waiting={shard === null
          ? 'I dati di Shard non sono disponibili in questo momento.'
          : shard.comparison ? undefined : 'Il confronto comparirà quando i PC collegati a Shard saranno abbastanza da restare anonimi.'} />}

      <p className="muted" style={{ fontSize: 11.5, marginTop: 14, display: 'flex', alignItems: 'center', gap: 8 }}><ShardSymbol size={12} /> {isPro ? "Lo storico resta su questo PC; assistenza e confronto arrivano da Shard." : "I dati restano su questo PC."}</p>
    </div>
  )
}
