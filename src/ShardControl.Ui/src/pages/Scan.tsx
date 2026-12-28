import { useState } from 'react'
import { api, openWindowsUri, type AppStatus, type CheckStatus, type ScanType } from '../api'
import { ShardLoader } from '../components/Icons'
import { useToast } from '../components/ui'

const OPTIONS: { type: ScanType; title: string; text: string }[] = [
  { type: 'quick', title: 'Rapida', text: 'Pochi minuti. Cartelle e processi più a rischio.' },
  { type: 'full', title: 'Completa', text: 'Da 30 a 90 minuti. Tutti i file del PC.' },
  { type: 'deep', title: 'Approfondita', text: 'Rapida più quello che l\'antivirus non guarda: programmi in avvio e firme, porte, SMBv1, Desktop remoto.' },
]

const KIND: Record<ScanType, string> = { quick: 'rapida', full: 'completa', deep: 'approfondita' }
const COLOR: Record<CheckStatus, string> = { ok: 'bg-ok', warning: 'bg-warn', critical: 'bg-crit', info: 'bg-off', unavailable: 'bg-off' }

export default function Scan({ status, onChanged }: { status: AppStatus; onChanged: () => Promise<void> }) {
  const toast = useToast()
  const [type, setType] = useState<ScanType>('quick')
  const scan = status.scan

  async function start() {
    try { await api.startScan(type); await onChanged() }
    catch (e) { toast('Scansione non avviata', (e as Error).message) }
  }

  const finished = !scan.running && scan.finishedAt

  return (
    <div className="page">
      <div className="ph"><div><div className="eyebrow">Motore Microsoft Defender</div><h2>Scansione</h2></div></div>
      <div className="scanopts">
        {OPTIONS.map((o, i) => (
          <button key={o.type} className={`so${type === o.type ? ' on' : ''}`} onClick={() => setType(o.type)} disabled={scan.running}>
            <span className="eyebrow">0{i + 1}</span><b>{o.title}</b><small>{o.text}</small>
          </button>
        ))}
      </div>
      <button className="btn" onClick={start} disabled={scan.running}>{scan.running ? 'Scansione in corso…' : 'Avvia scansione'}</button>

      {scan.running && (
        <div className="box" style={{ marginTop: 16 }}>
          <div className="progress"><div className="sweep" /></div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 10, color: 'var(--muted)', fontSize: 13 }}>
            <ShardLoader /> Scansione {KIND[scan.type ?? 'quick']} in corso: puoi continuare a usare il PC.
          </div>
        </div>
      )}

      {finished && (
        <div className="list">
          <div className="it">
            <span className={`st ${scan.threatsFound ? 'bg-crit' : 'bg-ok'}`} />
            <div className="tx">
              <b>{scan.message}</b>
              <small>Scansione {KIND[scan.type ?? 'quick']} terminata il {new Date(scan.finishedAt!).toLocaleString('it-IT')}</small>
            </div>
          </div>
        </div>
      )}

      {finished && scan.deepChecks && (
        <>
          <div className="eyebrow" style={{ margin: '18px 0 8px' }}>Controlli approfonditi Shard</div>
          <div className="list">
            {scan.deepChecks.map(c => (
              <div className="it" key={c.id}>
                <span className={`st ${COLOR[c.status]}`} />
                <div className="tx"><b>{c.title}</b><small>{c.detail}</small></div>
                {c.fix?.uri && <button className="btn sm line" onClick={() => { if (!openWindowsUri(c.fix!.uri!)) toast('Da aprire in Windows', 'Impostazioni › App › Avvio') }}>{c.fix.label}</button>}
              </div>
            ))}
          </div>
          <p className="muted" style={{ fontSize: 11.5, marginTop: 10 }}>Un programma senza firma non è per forza un virus: se non lo riconosci, chiedi a Shard prima di toglierlo.</p>
        </>
      )}
    </div>
  )
}
