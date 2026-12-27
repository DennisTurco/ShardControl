import { useEffect, useState } from 'react'
import { api, type AppStatus, type StatsReport } from '../api'
import { BarChart, LineChart, monthLabel } from '../components/Charts'
import { ShardLoader, ShardSymbol } from '../components/Icons'
import { scoreColor } from '../components/ui'

const fmtMonth = (iso: string) => new Date(`${iso}T00:00:00`).toLocaleDateString('it-IT', { month: 'long', year: 'numeric' })

export default function Stats({ status }: { status: AppStatus }) {
  const [s, setS] = useState<StatsReport | null>(null)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => { api.stats().then(setS).catch(e => setError((e as Error).message)) }, [])

  if (error) return <div className="page"><div className="error">{error}</div></div>
  if (!s) return <div className="page muted" style={{ display: 'flex', gap: 10, alignItems: 'center' }}><ShardLoader /> Caricamento…</div>

  const isPro = status.tier !== 'base'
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
        <svg className="wm" viewBox="100 14 292 460" fill="#45aaf2"><path d="M105 192 388 18 347 156 105 360Z" /><path d="M178 326 382 168 341 302 125 470Z" /></svg>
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
      <p className="muted" style={{ fontSize: 11.5, marginTop: 14, display: 'flex', alignItems: 'center', gap: 8 }}><ShardSymbol size={12} /> I dati restano su questo PC.</p>
    </div>
  )
}
