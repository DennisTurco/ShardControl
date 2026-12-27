import { useCallback, useEffect, useState } from 'react'
import { api, type AppStatus } from './api'
import { AppIcon, NavIcons, ShardLoader } from './components/Icons'
import Area from './pages/Area'
import Overview from './pages/Overview'
import Plans from './pages/Plans'
import Scan from './pages/Scan'

type Page = 'overview' | 'scan' | 'area' | 'plans'
const PAGES: { id: Page; label: string }[] = [
  { id: 'overview', label: 'Panoramica' },
  { id: 'scan', label: 'Scansione' },
  { id: 'area', label: 'Area cliente' },
  { id: 'plans', label: 'Piani e servizi' },
]

export default function App() {
  const [page, setPage] = useState<Page>('overview')
  const [status, setStatus] = useState<AppStatus | null>(null)
  const [error, setError] = useState<string | null>(null)

  const refresh = useCallback(async () => {
    try { setStatus(await api.status()); setError(null) }
    catch (e) { setError((e as Error).message) }
  }, [])

  // aggiornamento periodico: più frequente mentre c'è una scansione in corso
  useEffect(() => {
    refresh()
    const t = setInterval(refresh, status?.scan.running ? 2000 : 15000)
    return () => clearInterval(t)
  }, [refresh, status?.scan.running])

  const tierClass = status?.tier === 'vip' ? 'vip' : status?.tier === 'pro' ? 'pro' : ''

  return (
    <div className="shell">
      <aside className="side">
        <div className="brand"><AppIcon /><div><b>SHARD</b><small>CONTROL</small></div></div>
        {PAGES.map(p => (
          <button key={p.id} className={`nav${page === p.id ? ' on' : ''}`} onClick={() => setPage(p.id)}>
            {NavIcons[p.id]}{p.label}
          </button>
        ))}
        <div className="grow" />
        {status && (
          <div className={`tierbox ${tierClass}`}>
            {status.tier === 'base'
              ? <><b style={{ fontFamily: 'var(--font-display)' }}>Versione Base</b><br /><span className="muted">Hai un codice Shard? </span><a href="#" onClick={e => { e.preventDefault(); setPage('plans') }}>Attiva</a></>
              : <><span className="tag">{status.tier === 'vip' ? 'VIP' : 'Pro'}</span><div style={{ marginTop: 8 }}>{status.customerName}</div></>}
          </div>
        )}
      </aside>

      <main className="content">
        {error && !status && (
          <div className="box" style={{ maxWidth: 520 }}>
            <div className="eyebrow" style={{ color: 'var(--crit)' }}>Servizio non raggiungibile</div>
            <h3 style={{ margin: '6px 0' }}>Shard Control non risponde</h3>
            <p className="muted" style={{ margin: 0 }}>{error}. Riavvia il PC o chiama Shard se il problema continua.</p>
          </div>
        )}
        {!status && !error && <div style={{ display: 'flex', gap: 10, alignItems: 'center' }} className="muted"><ShardLoader /> Avvio in corso…</div>}
        {status && page === 'overview' && <Overview status={status} onChanged={refresh} />}
        {status && page === 'scan' && <Scan status={status} onChanged={refresh} />}
        {status && page === 'area' && <Area status={status} goPlans={() => setPage('plans')} />}
        {status && page === 'plans' && <Plans status={status} onChanged={refresh} />}
      </main>
    </div>
  )
}
