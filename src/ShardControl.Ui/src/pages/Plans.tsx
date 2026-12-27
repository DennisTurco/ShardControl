import { useState } from 'react'
import { api, type AppStatus, type Tier } from '../api'
import { useToast } from '../components/ui'

const PLANS: { tier: Tier; name: string; price: string; sub: string; items: string[] }[] = [
  { tier: 'base', name: 'Base', price: 'Gratis', sub: 'per tutti, senza account',
    items: ['Check-up e Shard Score', 'Scansioni con Microsoft Defender', 'Correzioni con un clic', 'Storico sul PC'] },
  { tier: 'pro', name: 'Pro', price: '€ — / mese', sub: 'oppure incluso nel contratto di assistenza',
    items: ['Tutto il Base', 'Monitoraggio continuo e allarmi a Shard', 'Assistenza tracciata', 'Area cliente, report mensile'] },
  { tier: 'vip', name: 'VIP', price: '€ — / mese', sub: 'quota fissa · da valutare',
    items: ['Tutto il Pro', 'Priorità massima', 'Servizi extra dedicati'] },
]

const sourceText = { none: '', assistanceContract: 'incluso nel contratto di assistenza', subscription: 'abbonamento a Shard Control' }

export default function Plans({ status, onChanged }: { status: AppStatus; onChanged: () => Promise<void> }) {
  const toast = useToast()
  const [code, setCode] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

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

  return (
    <div className="page">
      <div className="ph"><div><div className="eyebrow">Shard Control</div><h2>Piani e servizi</h2></div>
        {status.tier !== 'base' && <span className="chip ok">{status.tier.toUpperCase()} attivo{status.planUntil ? ` · fino al ${new Date(status.planUntil).toLocaleDateString('it-IT')}` : ''}</span>}</div>

      <div className="plans">
        {PLANS.map(p => (
          <div key={p.tier} className={`plan${status.tier === p.tier ? ' cur' : ''}`}>
            {status.tier === p.tier && <span className="tag top">Il tuo piano</span>}
            <div className="pn">{p.name}</div>
            <div style={{ fontFamily: 'var(--font-display)', fontSize: 26, fontWeight: 700 }}>{p.price}</div>
            <small className="muted">{p.sub}</small>
            <ul>{p.items.map(i => <li key={i}>{i}</li>)}</ul>
          </div>
        ))}
      </div>

      <div className="box" style={{ marginTop: 14, maxWidth: 560 }}>
        {status.tier === 'base' ? (
          <>
            <div className="eyebrow">Hai un codice Shard?</div>
            <p className="muted" style={{ margin: '6px 0 0', fontSize: 13 }}>Lo ricevi da Shard con il contratto di assistenza o con l'abbonamento. Il PC invierà solo dati tecnici, mai i tuoi file.</p>
            <label className="field">Codice di attivazione
              <input value={code} onChange={e => setCode(e.target.value)} placeholder="SHRD-XXXX-XXXX" maxLength={16} onKeyDown={e => e.key === 'Enter' && activate()} />
            </label>
            {error && <div className="error">{error}</div>}
            <div style={{ marginTop: 14 }}><button className="btn" onClick={activate} disabled={busy || code.trim().length < 12}>Attiva</button></div>
            {!status.cloudConfigured && <p className="muted" style={{ fontSize: 12, marginTop: 12 }}>Su questo PC il collegamento a Shard non è ancora configurato.</p>}
          </>
        ) : (
          <>
            <div className="eyebrow">Collegato a Shard</div>
            <h3 style={{ margin: '6px 0 4px' }}>{status.customerName}</h3>
            <p className="muted" style={{ margin: 0, fontSize: 13 }}>{status.tier.toUpperCase()} · {sourceText[status.planSource]}{status.lastSync ? ` · ultimo invio ${new Date(status.lastSync).toLocaleString('it-IT')}` : ''}</p>
            <div style={{ marginTop: 14 }}><button className="btn line sm" onClick={deactivate} disabled={busy}>Scollega questo PC</button></div>
          </>
        )}
      </div>
    </div>
  )
}
