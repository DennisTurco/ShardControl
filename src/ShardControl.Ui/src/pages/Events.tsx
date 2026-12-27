import { useEffect, useState } from 'react'
import { api, type AppStatus, type SecurityEvent, type Severity } from '../api'
import { ShardLoader } from '../components/Icons'

const COLOR: Record<Severity, string> = { crit: 'var(--crit)', warn: 'var(--warn)', ok: 'var(--ok)', info: 'var(--primary-2)' }
const BG: Record<Severity, string> = { crit: 'bg-crit', warn: 'bg-warn', ok: 'bg-ok', info: 'bg-off' }
const date = (iso: string) => new Date(iso).toLocaleDateString('it-IT')
const time = (iso: string) => new Date(iso).toLocaleTimeString('it-IT', { hour: '2-digit', minute: '2-digit' })

export default function Events({ status, goPlans }: { status: AppStatus; goPlans: () => void }) {
  const [events, setEvents] = useState<SecurityEvent[] | null>(null)
  const [selId, setSelId] = useState<number | null>(null)
  const isPro = status.tier !== 'base'

  useEffect(() => {
    const load = () => api.events().then(setEvents).catch(() => setEvents([]))
    load()
    const t = setInterval(load, 20000)
    return () => clearInterval(t)
  }, [status.isolated])

  if (!events) return <div className="page muted" style={{ display: 'flex', gap: 10, alignItems: 'center' }}><ShardLoader /> Caricamento…</div>
  const x = events.find(e => e.id === selId) ?? events[0]

  return (
    <div className="page">
      <div className="ph"><div><div className="eyebrow">Cosa è successo e cosa è stato fatto</div><h2>Eventi</h2></div>
        <span className="muted" style={{ fontSize: 12 }}>{isPro ? 'Con Shard Control Pro: anche cosa ha fatto Shard' : 'Versione gratuita: quello che è successo sul PC'}</span></div>
      {events.length === 0 ? (
        <div className="box"><p className="muted" style={{ margin: 0 }}>Nessun evento finora. Qui compariranno le minacce bloccate, le correzioni, le scansioni e tutto quello che succede al PC.</p></div>
      ) : (
        <div className="evgrid">
          <div className="list inc-list" style={{ marginTop: 0 }}>
            {events.map(e => (
              <button key={e.id} className={`it${e === x ? ' sel' : ''}`} onClick={() => setSelId(e.id)}>
                <span className={`st ${BG[e.severity]}`} /><div className="tx"><b>{e.title}</b><small>{date(e.at)} · {e.detail}</small></div>
              </button>
            ))}
          </div>
          <div className="box">
            <div className="eyebrow">{date(x.at)} · {x.detail}</div>
            <h3 style={{ margin: '6px 0 16px' }}>{x.title}</h3>
            <div className="itl">
              {x.steps.map((s, k) => (
                <div className="ev" key={k}>
                  <div className="tm">{time(s.at)}</div>
                  <div className="dot" style={{ background: COLOR[s.severity] }} />
                  <div><b>{s.title}{s.byShard && <span className="who">Shard</span>}</b><small>{s.detail}</small></div>
                </div>
              ))}
            </div>
            {!isPro && (
              <div className="cta">
                <div><div className="eyebrow">Shard Control Pro</div><div style={{ fontSize: 13, color: '#cfd8e3' }}>Con Pro Shard riceve l'avviso, controlla il PC da remoto e ti dice cosa fare.</div></div>
                <button className="btn sm" style={{ marginLeft: 'auto' }} onClick={goPlans}>Scopri</button>
              </div>
            )}
          </div>
        </div>
      )}
    </div>
  )
}
