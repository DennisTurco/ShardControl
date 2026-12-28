import { useCallback, useEffect, useState } from 'react'
import { api, area, type AppStatus, type AreaStatus, type EmergencyState } from './api'
import { AppIcon, NavIcons, ShardLoader } from './components/Icons'
import { useToast } from './components/ui'
import Area from './pages/Area'
import Events from './pages/Events'
import Hardware from './pages/Hardware'
import Health from './pages/Health'
import Stats from './pages/Stats'
import Overview from './pages/Overview'
import Plans from './pages/Plans'
import Profile from './pages/Profile'
import { initials } from './user'
import Scan from './pages/Scan'

type Page = 'overview' | 'stats' | 'scan' | 'hardware' | 'health' | 'events' | 'area' | 'plans' | 'profile'
const PAGES: { id: Exclude<Page, 'profile'>; label: string }[] = [
  { id: 'overview', label: 'Panoramica' },
  { id: 'stats', label: 'Statistiche' },
  { id: 'scan', label: 'Scansione' },
  { id: 'hardware', label: 'Hardware' },
  { id: 'health', label: 'Salute' },
  { id: 'events', label: 'Eventi' },
  { id: 'area', label: 'Area cliente' },
  { id: 'plans', label: 'Piani e servizi' },
]

export default function App() {
  const [page, setPage] = useState<Page>('overview')
  const [status, setStatus] = useState<AppStatus | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [panic, setPanic] = useState(false)
  const [areaState, setAreaState] = useState<AreaStatus | null>(null)
  const toast = useToast()

  // accesso all'area cliente: serve anche alla barra laterale (utente e impostazioni profilo)
  useEffect(() => { area.status().then(setAreaState).catch(() => setAreaState({ configured: false, user: null })) }, [])

  async function logout() {
    setAreaState(await area.logout())
    if (page === 'profile') setPage('area')
    toast("Sei uscito dall'area cliente")
  }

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
        <button className="panic" onClick={() => setPanic(true)}>⛔ Emergenza</button>
        {status && (
          <div className={`tierbox ${tierClass}`}>
            {status.tier === 'base'
              ? <><b style={{ fontFamily: 'var(--font-display)' }}>Versione Base</b><br /><span className="muted">Hai un codice Shard? </span><a href="#" onClick={e => { e.preventDefault(); setPage('plans') }}>Attiva</a></>
              : <><span className="tag">{status.tier === 'vip' ? 'VIP' : 'Pro'}</span><div className="muted" style={{ marginTop: 8 }}>PC collegato a</div><b>{status.customerName}</b></>}
          </div>
        )}
        {areaState?.user && (
          <div className="user-info">
            <div className="user-avatar">{initials(areaState.user)}</div>
            <div className="user-details"><b>{areaState.user.username}</b><small>{areaState.user.email}</small></div>
            <button className={`icon-btn${page === 'profile' ? ' on' : ''}`} onClick={() => setPage('profile')} title="Impostazioni profilo" aria-label="Impostazioni profilo">{GearIcon}</button>
            <button className="icon-btn" onClick={logout} title="Esci dall'area cliente" aria-label="Esci dall'area cliente">{LogoutIcon}</button>
          </div>
        )}
      </aside>

      <main className="content">
        {status?.isolated && (
          <div className="isolated">
            <b>PC isolato dalla rete</b><span>Il pulsante di emergenza ha scollegato internet e la rete dell'ufficio.</span>
            <button className="btn sm line" onClick={() => setPanic(true)}>Dettagli</button>
          </div>
        )}
        {error && !status && (
          <div className="box" style={{ maxWidth: 520 }}>
            <div className="eyebrow" style={{ color: 'var(--crit)' }}>Servizio non raggiungibile</div>
            <h3 style={{ margin: '6px 0' }}>Shard Control non risponde</h3>
            <p className="muted" style={{ margin: 0 }}>{error}. Riavvia il PC o chiama Shard se il problema continua.</p>
          </div>
        )}
        {!status && !error && <div style={{ display: 'flex', gap: 10, alignItems: 'center' }} className="muted"><ShardLoader /> Avvio in corso…</div>}
        {status && page === 'overview' && <Overview status={status} onChanged={refresh} />}
        {status && page === 'stats' && <Stats status={status} goPlans={() => setPage('plans')} />}
        {status && page === 'scan' && <Scan status={status} onChanged={refresh} />}
        {status && page === 'hardware' && <Hardware />}
        {status && page === 'health' && <Health status={status} goPlans={() => setPage('plans')} />}
        {status && page === 'events' && <Events status={status} goPlans={() => setPage('plans')} />}
        {status && page === 'area' && <Area status={status} areaState={areaState} onAreaState={setAreaState} goPlans={() => setPage('plans')} goProfile={() => setPage('profile')} />}
        {status && page === 'profile' && <Profile user={areaState?.user ?? null} onAreaState={setAreaState} goArea={() => setPage('area')} />}
        {status && page === 'plans' && <Plans status={status} onChanged={refresh} goArea={() => setPage('area')} />}
      </main>
      {panic && <EmergencyDialog onClose={() => setPanic(false)} onChanged={refresh} />}
    </div>
  )
}

const GearIcon = <svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="3" /><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z" /></svg>
const LogoutIcon = <svg viewBox="0 0 24 24"><path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4M16 17l5-5-5-5M21 12H9" /></svg>

/** Pulsante di emergenza: conferma, isola il PC (avvisando Shard), poi permette di ricollegare la rete. */
function EmergencyDialog({ onClose, onChanged }: { onClose: () => void; onChanged: () => Promise<void> }) {
  const [state, setState] = useState<EmergencyState | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => { api.emergency().then(setState).catch(e => setError((e as Error).message)) }, [])

  async function run(action: () => Promise<EmergencyState>) {
    setBusy(true); setError(null)
    try { setState(await action()); await onChanged() }
    catch (e) { setError((e as Error).message) }
    finally { setBusy(false) }
  }

  const isolated = state?.isolated
  return (
    <div className="modal" onClick={busy ? undefined : onClose}>
      <div className="mbox danger" onClick={e => e.stopPropagation()}>
        <div className="eyebrow" style={{ color: 'var(--crit)' }}>Pulsante di emergenza</div>
        <h3 style={{ margin: '6px 0' }}>{isolated ? 'PC isolato' : state?.message ? 'Rete ricollegata' : 'Pensi che il PC sia sotto attacco?'}</h3>
        <p className="muted" style={{ fontSize: 13.5, margin: 0 }}>
          {isolated ? state?.message
            : state?.message ?? "Il PC viene scollegato da internet e dalla rete dell'ufficio, così un'infezione non si allarga agli altri PC. Parte subito una scansione rapida."}
        </p>
        {isolated && state?.since && <p className="muted" style={{ fontSize: 12, margin: '10px 0 0' }}>Isolato dalle {new Date(state.since).toLocaleTimeString('it-IT', { hour: '2-digit', minute: '2-digit' })}. Ricollega la rete solo quando Shard o un tecnico ti dicono che è tutto a posto.</p>}
        {error && <div className="error">{error}</div>}
        <div style={{ display: 'flex', gap: 10, marginTop: 20, justifyContent: 'flex-end' }}>
          {isolated ? (
            <>
              <button className="btn line" onClick={onClose} disabled={busy}>Chiudi</button>
              <button className="btn line" onClick={() => run(api.restoreNetwork)} disabled={busy}>{busy ? 'Ricollego…' : 'Ricollega la rete'}</button>
            </>
          ) : state?.message ? (
            <button className="btn" onClick={onClose}>Chiudi</button>
          ) : (
            <>
              <button className="btn line" onClick={onClose} disabled={busy}>Annulla</button>
              <button className="btn red" onClick={() => run(api.isolate)} disabled={busy || !state}>{busy ? 'Isolo il PC…' : 'Isola il PC'}</button>
            </>
          )}
        </div>
      </div>
    </div>
  )
}
