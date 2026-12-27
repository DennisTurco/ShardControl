import { useEffect, useState } from 'react'
import { api, type AppStatus, type CpuPoint, type LiveHealth, type StabilityReport } from '../api'
import { ProLock } from '../components/Charts'
import { ShardLoader } from '../components/Icons'

const tempColor = (t: number | null, warn: number, crit: number) => (t == null ? undefined : t >= crit ? 'var(--crit)' : t >= warn ? 'var(--warn)' : undefined)
const day = (iso: string) => new Date(iso).toLocaleString('it-IT', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' })

export default function Health({ status, goPlans }: { status: AppStatus; goPlans: () => void }) {
  const [live, setLive] = useState<LiveHealth | null>(null)
  const [stab, setStab] = useState<StabilityReport | null>(null)
  const [cpu, setCpu] = useState<CpuPoint[]>([])
  const isPro = status.tier !== 'base'

  useEffect(() => {
    let alive = true
    const read = () => api.live().then(l => alive && setLive(l)).catch(() => {})
    read()
    const t = setInterval(read, 3000)
    api.stability().then(setStab).catch(() => {})
    api.cpuWeek().then(setCpu).catch(() => {})
    return () => { alive = false; clearInterval(t) }
  }, [])

  const tile = (label: string, value: string, sub: string, color?: string) => (
    <div className="tc"><div className="eyebrow" style={{ color: 'var(--muted)' }}>{label}</div><div className="v" style={{ color }}>{value}</div><small className="muted">{sub}</small></div>
  )
  const t = (v: number | null) => (v == null ? '—' : `${v}°`)

  return (
    <div className="page">
      <div className="ph"><div><div className="eyebrow">In tempo reale</div><h2>Temperature e stabilità</h2></div>
        <span className="muted" style={{ fontSize: 12 }}>aggiornamento ogni 3 s</span></div>

      <div className="tiles4">
        {tile('Carico CPU', live?.cpuLoadPercent == null ? '—' : `${live.cpuLoadPercent}%`, 'in questo momento', live?.cpuLoadPercent != null && live.cpuLoadPercent > 85 ? 'var(--warn)' : undefined)}
        {tile('Memoria', live?.ramUsedPercent == null ? '—' : `${live.ramUsedPercent}%`, live?.ramTotalBytes ? `di ${Math.round(live.ramTotalBytes / 2 ** 30)} GB` : 'RAM usata', live?.ramUsedPercent != null && live.ramUsedPercent > 90 ? 'var(--warn)' : undefined)}
        {tile('CPU', t(live?.cpuTemperatureC ?? null), live?.cpuTemperatureC == null ? 'non leggibile su questo PC' : 'zona termica', tempColor(live?.cpuTemperatureC ?? null, 80, 92))}
        {tile('Disco', t(live?.diskTemperatureC ?? null), live?.diskTemperatureC == null ? 'non leggibile su questo PC' : 'SSD / disco', tempColor(live?.diskTemperatureC ?? null, 55, 65))}
      </div>

      {!stab ? <div className="muted" style={{ display: 'flex', gap: 10, alignItems: 'center', marginTop: 14 }}><ShardLoader /> Lettura del registro di Windows…</div> : (
        <div className="list">
          <div className="it"><span className={`st ${stab.blueScreens ? 'bg-crit' : 'bg-ok'}`} /><div className="tx"><b>Schermate blu</b>
            <small>{stab.blueScreens ? `${stab.blueScreens} negli ultimi ${stab.days} giorni: chiedi a Shard di controllare` : `Nessuna negli ultimi ${stab.days} giorni`}</small></div></div>
          <div className="it"><span className={`st ${stab.unexpectedShutdowns.length ? 'bg-warn' : 'bg-ok'}`} /><div className="tx"><b>Spegnimenti improvvisi</b>
            <small>{stab.unexpectedShutdowns.length ? `${stab.unexpectedShutdowns.length} · l'ultimo il ${day(stab.unexpectedShutdowns[stab.unexpectedShutdowns.length - 1])} · possibile mancanza di corrente` : 'Nessuno'}</small></div></div>
          <div className="it"><span className={`st ${stab.appCrashes.length ? 'bg-warn' : 'bg-ok'}`} /><div className="tx"><b>Crash di applicazioni</b>
            <small>{stab.appCrashes.length ? `${stab.appCrashes.reduce((a, c) => a + c.count, 0)} in ${stab.days} giorni · ${stab.appCrashes.map(c => `${c.app} (${c.count})`).join(', ')}` : 'Nessuno'}</small></div></div>
          <div className="it"><span className={`st ${stab.averageBootSeconds != null && stab.averageBootSeconds > 60 ? 'bg-warn' : 'bg-ok'}`} /><div className="tx"><b>Avvio di Windows</b>
            <small>{stab.averageBootSeconds != null ? `${stab.averageBootSeconds} secondi di media` : 'Tempo non disponibile'}</small></div></div>
        </div>
      )}

      <ProLock locked={!isPro} text="Storico, medie e allarmi sui componenti" onUnlock={goPlans}>
        <div className="chart-box" style={{ marginTop: 14 }}>
          <div className="eyebrow" style={{ color: 'var(--muted)' }}>CPU · 7 giorni · <span style={{ color: 'var(--primary-2)' }}>media</span> / <span style={{ color: 'var(--warn)' }}>massima</span> per ora</div>
          <CpuChart points={cpu} />
        </div>
      </ProLock>
      {!isPro && <p className="muted" style={{ fontSize: 12, marginTop: 8 }}>Con Pro Shard tiene d'occhio temperature e stabilità e ti avvisa prima che un pezzo si guasti.</p>}
    </div>
  )
}

function CpuChart({ points }: { points: CpuPoint[] }) {
  const W = 700, H = 130
  if (points.length < 2) return <p className="muted" style={{ fontSize: 13 }}>Servono almeno due ore di dati: Shard Control li raccoglie ogni 15 minuti.</p>
  const x = (i: number) => (i * W) / (points.length - 1)
  const y = (v: number) => H - 6 - (v / 100) * (H - 12)
  const line = (k: 'average' | 'max') => points.map((p, i) => `${i ? 'L' : 'M'}${x(i).toFixed(1)},${y(p[k]).toFixed(1)}`).join(' ')
  return (
    <svg viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" style={{ width: '100%', height: 130, display: 'block', marginTop: 8 }}>
      {[25, 50, 75].map(v => <line key={v} x1="0" x2={W} y1={y(v)} y2={y(v)} stroke="#222" strokeDasharray="3 5" />)}
      <path d={line('max')} fill="none" stroke="#ffa31a" strokeWidth="1.2" opacity=".7" />
      <path d={line('average')} fill="none" stroke="#45aaf2" strokeWidth="2" />
    </svg>
  )
}
