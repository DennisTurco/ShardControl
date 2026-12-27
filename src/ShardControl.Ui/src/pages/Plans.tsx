import { useRef, useState } from 'react'
import { api, type AppStatus, type Tier } from '../api'
import { AppIcon } from '../components/Icons'
import { useToast } from '../components/ui'

// Contenuti dei piani come nella demo approvata (Analisi/Demo Shard Control.html). Prezzi ancora da definire.
const PLANS: { tier: Tier; name: string; price: string; sub: string; items: string[]; proposal?: boolean }[] = [
  { tier: 'base', name: 'Base', price: 'Gratis', sub: 'per tutti, senza account',
    items: ['Check-up, Shard Score e correzioni', 'Scansioni rapida, completa e approfondita', 'Radar di rete, Guardia USB, scudo anti-ransomware', 'Hardware, temperature, consigli', 'I tuoi eventi sul PC', 'Contatti e servizi di Shard'] },
  { tier: 'pro', name: 'Pro', price: '€ —', sub: 'prezzo da definire · oppure incluso nel contratto di assistenza',
    items: ['Tutto il Base', 'Monitoraggio continuo e allarmi a Shard', 'Storico di temperature e stabilità', 'Eventi con gli interventi di Shard', 'Assistenza tracciata, risposta entro 24 h', 'Report mensile, attestato, registro GDPR', 'Prova mensile di ripristino del backup'] },
  { tier: 'vip', name: 'VIP', price: '€ —', sub: 'quota fissa · da valutare', proposal: true,
    items: ['Tutto il Pro', 'Priorità massima: risposta entro 2 h lavorative', 'Primi in coda per le richieste e gli interventi', 'Assistenza anche la sera e il sabato mattina', 'PC sostitutivo in prestito se il tuo si guasta', 'Check-up trimestrale con un tecnico Shard, con chiamata', "Monitoraggio di NAS, stampanti e rete dell'ufficio", 'Formazione anti-phishing annuale per il personale'] },
]

const SHARD_MAIL = 'info@shardpc.it'
const SHARD_PHONE = '+39 327 625 7535'
const mailto = (subject: string) => `mailto:${SHARD_MAIL}?subject=${encodeURIComponent(subject)}`
const day = (iso: string) => new Date(iso).toLocaleDateString('it-IT')

export default function Plans({ status, onChanged, goArea }: { status: AppStatus; onChanged: () => Promise<void>; goArea: () => void }) {
  const toast = useToast()
  const [code, setCode] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const howRef = useRef<HTMLDivElement>(null)
  const codeRef = useRef<HTMLInputElement>(null)
  const isBase = status.tier === 'base'
  const tierName = status.tier === 'vip' ? 'VIP' : 'Pro'

  async function activate() {
    setBusy(true); setError(null)
    try {
      const s = await api.activate(code)
      toast('PC collegato a Shard', `${s.customerName ?? ''} · ${s.tier.toUpperCase()}`)
      setCode('')
      await onChanged()
    } catch (e) { setError((e as Error).message) }
    finally { setBusy(false) }
  }

  async function deactivate() {
    setBusy(true)
    try { await api.deactivate(); toast('PC scollegato', 'Torni alla versione Base: lo storico resta sul PC.'); await onChanged() }
    finally { setBusy(false) }
  }

  const goCode = () => { codeRef.current?.scrollIntoView({ behavior: 'smooth', block: 'center' }); codeRef.current?.focus() }

  return (
    <div className="page">
      <div className="ph"><div><div className="eyebrow">Shard Control</div><h2>Piani e servizi</h2></div>
        {!isBase && <span className="chip ok">{tierName} attivo{status.planUntil ? ` · fino al ${day(status.planUntil)}` : ''}</span>}</div>

      {!isBase && (
        <div className="plan-banner">
          <AppIcon size={30} />
          <div style={{ flex: 1 }}>
            <b>{status.planSource === 'assistanceContract' ? `Shard Control ${tierName} incluso nel tuo contratto di assistenza` : `Shard Control ${tierName} · abbonamento`}</b>
            <div className="muted" style={{ fontSize: 12.5 }}>
              {status.customerName}{' · '}
              {status.planSource === 'assistanceContract' ? `finché il contratto è attivo, il ${tierName} è attivo` : status.planUntil ? `rinnovo il ${day(status.planUntil)}` : 'abbonamento attivo'}
            </div>
          </div>
          <button className="btn line sm" onClick={goArea}>{status.planSource === 'assistanceContract' ? 'Vedi il contratto' : 'Area cliente'}</button>
        </div>
      )}

      <div className="plans">
        {PLANS.map(p => {
          const current = status.tier === p.tier
          return (
            <div key={p.tier} className={`plan${current ? ' cur' : ''}${p.tier === 'vip' ? ' vip' : ''}`}>
              {current ? <span className="tag top">Il tuo piano</span> : p.proposal && <span className="proposal top">Proposta</span>}
              <div className="pn">{p.name}</div>
              <div className="pv">{p.price}{p.tier !== 'base' && <small> / mese</small>}</div>
              <small className="muted">{p.sub}</small>
              <ul>{p.items.map(i => <li key={i}>{i}</li>)}</ul>
              <div className="plan-act">
                {p.tier === 'base' && !current && <span className="muted" style={{ fontSize: 12 }}>Sempre incluso</span>}
                {p.tier === 'pro' && isBase && <button className="btn sm" onClick={() => howRef.current?.scrollIntoView({ behavior: 'smooth' })}>Come ottenerlo</button>}
                {p.tier === 'vip' && !current && <a className="btn line sm" href={mailto('Shard Control VIP: richiesta di informazioni')}>Richiedi informazioni</a>}
              </div>
            </div>
          )
        })}
      </div>

      {isBase && (
        <div className="how" ref={howRef}>
          <div className="box">
            <div className="eyebrow">Modo 1 · Abbonamento</div>
            <h4>Abbonati a Shard Control Pro</h4>
            <p className="muted">Un canone fisso solo per l'app e il monitoraggio, anche senza altri servizi Shard. Prezzo da definire.</p>
            <a className="btn line sm" href={mailto('Shard Control Pro: abbonamento')}>Richiedi informazioni</a>
          </div>
          <div className="box hl">
            <div className="eyebrow">Modo 2 · Contratto di assistenza</div>
            <h4>Incluso con il contratto di assistenza</h4>
            <p className="muted">Chi ha un contratto di assistenza attivo con Shard ha il Pro incluso, senza costi in più, finché il contratto è attivo.</p>
            <button className="btn line sm" onClick={goCode}>Ho già un codice</button>
          </div>
        </div>
      )}

      <div className="g2c even" style={{ alignItems: 'start' }}>
        <div className="box">
          {isBase ? (
            <>
              <div className="eyebrow">Hai un codice Shard?</div>
              <p className="muted" style={{ margin: '6px 0 0', fontSize: 13 }}>Lo ricevi da Shard con il contratto di assistenza o con l'abbonamento. Il PC invierà solo dati tecnici, mai i tuoi file.</p>
              <label className="field">Codice di attivazione
                <input ref={codeRef} value={code} onChange={e => setCode(e.target.value)} placeholder="SHRD-XXXX-XXXX" maxLength={16} onKeyDown={e => e.key === 'Enter' && activate()} />
              </label>
              {error && <div className="error">{error}</div>}
              <div style={{ marginTop: 14 }}><button className="btn" onClick={activate} disabled={busy || code.trim().length < 12}>Attiva</button></div>
              {!status.cloudConfigured && <p className="muted" style={{ fontSize: 12, marginTop: 12 }}>Su questo PC il collegamento a Shard non è ancora configurato.</p>}
            </>
          ) : (
            <>
              <div className="eyebrow">Collegato a Shard</div>
              <h3 style={{ margin: '6px 0 4px' }}>{status.customerName}</h3>
              <p className="muted" style={{ margin: 0, fontSize: 13 }}>{tierName}{status.lastSync ? ` · ultimo invio ${new Date(status.lastSync).toLocaleString('it-IT')}` : ''}</p>
              <div style={{ marginTop: 14 }}><button className="btn line sm" onClick={deactivate} disabled={busy}>Scollega questo PC</button></div>
            </>
          )}
        </div>

        {isBase ? (
          <div className="box">
            <div className="eyebrow">Parla con Shard</div>
            <p className="muted" style={{ margin: '6px 0 12px', fontSize: 13 }}>Assistenza PC, computer su misura e siti web, seguiti da persone vere.</p>
            <div className="r"><span>Telefono</span><b>{SHARD_PHONE}</b></div>
            <div className="r"><span>Email</span><b><a href={`mailto:${SHARD_MAIL}`}>{SHARD_MAIL}</a></b></div>
            <div className="r"><span>Sito</span><b>shardpc.it</b></div>
          </div>
        ) : (
          <div className="box tight">
            <div className="boxhead pad"><div className="eyebrow">I tuoi documenti</div><span className="chip off">In arrivo</span></div>
            <table className="tk"><thead><tr><th>Documento</th><th>Dettaglio</th></tr></thead><tbody>
              <tr><td>Report mensile</td><td className="muted">Score, minacce e interventi del mese</td></tr>
              <tr><td>Attestato "Protetto da Shard"</td><td className="muted">{status.planUntil ? `valido fino al ${day(status.planUntil)}` : 'valido col piano'}</td></tr>
              <tr><td>Registro delle misure di sicurezza</td><td className="muted">per il GDPR</td></tr>
            </tbody></table>
          </div>
        )}
      </div>
    </div>
  )
}
