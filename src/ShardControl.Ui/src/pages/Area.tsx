import { useCallback, useEffect, useState, type FormEvent, type ReactNode } from 'react'
import {
  ApiError, area, type AppStatus, type AreaStatus, type PortalActiveService, type PortalDashboard,
  type PortalIntervention, type PortalTicket, type PortalUser,
} from '../api'
import { ShardLoader, ShardSymbol } from '../components/Icons'
import { useToast } from '../components/ui'

// Etichette come nel portale clienti di GestioPro (frontend/src/types/index.ts)
const TICKET_STATUS: Record<number, [string, string]> = { 1: ['Da fare', 'off'], 2: ['In corso', 'warn'], 3: ['Completato', 'ok'], 4: ['Annullato', 'crit'] }
const URGENCY: [number, string, string][] = [
  [1, 'Bassa', 'Bassa: posso aspettare'],
  [2, 'Media', 'Media: mi rallenta il lavoro'],
  [3, 'Alta', 'Alta: non riesco a lavorare'],
  [4, 'Critica', "Critica: è bloccata tutta l'attività"],
]
const TICKET_GROUPS: [string, string[]][] = [
  ['Computer e dispositivi', ['Il computer non si accende', 'Il computer è lento o si blocca', 'Problema con la stampante o lo scanner', 'Problema con monitor, tastiera o mouse']],
  ['Internet e rete', ['Internet non funziona', 'Problema con il Wi-Fi', 'Problema con la posta elettronica']],
  ['Programmi', ['Un programma non funziona', 'Installazione o aggiornamento di un programma']],
  ['Sicurezza e dati', ['Virus, malware o email sospette', 'Recupero di dati o backup', 'Accesso ad account o password']],
  ['Altro', ['Richiesta di informazioni', 'Altro problema']],
]
const CONTRACT_CHIP: Record<string, string> = { Attivo: 'ok', 'In scadenza': 'warn', Scaduto: 'crit' }

const day = (iso: string) => new Date(iso.length === 10 ? `${iso}T00:00:00` : iso).toLocaleDateString('it-IT')
const dayTime = (iso: string) => new Date(iso).toLocaleString('it-IT', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
const duration = (from: string, to: string | null) => {
  if (!to) return 'in corso'
  const min = Math.round((new Date(to).getTime() - new Date(from).getTime()) / 60000)
  return min < 60 ? `${min} min` : `${Math.floor(min / 60)} h ${min % 60 ? `${min % 60} min` : ''}`.trim()
}

function shardControlPlan(s: AppStatus) {
  if (s.tier === 'vip') return 'VIP · abbonamento'
  if (s.tier === 'pro') return s.planSource === 'assistanceContract' ? 'Pro · incluso nel contratto' : 'Pro · abbonamento'
  return 'Base · non collegato'
}

function TicketChip({ status }: { status: number }) {
  const [label, cls] = TICKET_STATUS[status] ?? ['—', 'off']
  return <span className={`chip ${cls}`}>{label}</span>
}

function Modal({ children, onClose, width = 520 }: { children: ReactNode; onClose: () => void; width?: number }) {
  return (
    <div className="modal" onClick={onClose}>
      <div className="mbox cut" style={{ width }} onClick={e => e.stopPropagation()}>{children}</div>
    </div>
  )
}

export default function Area({ status, goPlans }: { status: AppStatus; goPlans: () => void }) {
  const [state, setState] = useState<AreaStatus | null>(null)
  const [error, setError] = useState<string | null>(null)

  const load = useCallback(async () => {
    try { setState(await area.status()); setError(null) }
    catch (e) { setError((e as Error).message) }
  }, [])
  useEffect(() => { load() }, [load])

  if (error && !state) return <div className="page"><div className="error">{error}</div></div>
  if (!state) return <div className="page muted" style={{ display: 'flex', gap: 10, alignItems: 'center' }}><ShardLoader /> Caricamento…</div>

  if (!state.configured) {
    return (
      <div className="page">
        <div className="ph"><div><div className="eyebrow">Solo per i clienti Shard</div><h2>Area cliente</h2></div></div>
        <div className="box" style={{ maxWidth: 520 }}>
          <p className="muted" style={{ margin: 0 }}>Su questo PC il collegamento a Shard non è configurato, quindi l'area cliente non è disponibile. Puoi sempre usare il portale clienti dal browser.</p>
        </div>
      </div>
    )
  }

  return state.user
    ? <Dashboard user={state.user} status={status} onState={setState} />
    : <Login isShard={status.tier !== 'base'} goPlans={goPlans} onState={setState} />
}

function Login({ isShard, goPlans, onState }: { isShard: boolean; goPlans: () => void; onState: (s: AreaStatus) => void }) {
  const toast = useToast()
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true); setError(null)
    try {
      const s = await area.login(username, password)
      toast('Accesso effettuato', s.user ? `Benvenuto, ${s.user.name} ${s.user.surname}.` : undefined)
      onState(s)
    } catch (err) { setError((err as Error).message) }
    finally { setBusy(false) }
  }

  return (
    <div className="page">
      <div className="ph"><div><div className="eyebrow">Solo per i clienti Shard</div><h2>Area cliente</h2></div></div>
      <form className="login cut" onSubmit={submit}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 10, marginBottom: 14 }}>
          <ShardSymbol size={22} /><b style={{ fontFamily: 'var(--font-display)', letterSpacing: '.2em' }}>SHARD</b><span className="muted" style={{ fontSize: 12 }}>· area cliente</span>
        </div>
        <p className="muted" style={{ fontSize: 13, margin: '0 0 14px' }}>Contratto, assistenze, ticket, servizi e profilo. Accedi con le credenziali del portale clienti: l'accesso resta memorizzato su questo PC.</p>
        <label>Email o username<input value={username} onChange={e => setUsername(e.target.value)} autoComplete="username" autoFocus /></label>
        <label>Password<input type="password" value={password} onChange={e => setPassword(e.target.value)} autoComplete="current-password" /></label>
        {error && <div className="error" style={{ margin: '0 0 12px' }}>{error}</div>}
        <button className="btn" disabled={busy || !username.trim() || !password}>{busy ? 'Accesso…' : 'Accedi'}</button>
        <p className="muted" style={{ fontSize: 12, margin: '14px 0 0' }}>
          {isShard
            ? 'Lo stato di sicurezza del PC lo vedono tutti; contratto, ticket e profilo solo chi accede.'
            : <>Non sei ancora cliente Shard? <a href="#" onClick={e => { e.preventDefault(); goPlans() }}>Scopri i servizi</a></>}
        </p>
      </form>
    </div>
  )
}

type Dialog = null | 'ticket' | 'contract' | 'tickets' | 'interventions'

function Dashboard({ user, status, onState }: { user: PortalUser; status: AppStatus; onState: (s: AreaStatus) => void }) {
  const toast = useToast()
  const [data, setData] = useState<PortalDashboard | null>(null)
  const [services, setServices] = useState<PortalActiveService[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [dialog, setDialog] = useState<Dialog>(null)

  // accesso scaduto o revocato: si torna alla schermata di accesso
  const handle = useCallback(async (e: unknown) => {
    if (e instanceof ApiError && e.status === 401) { toast('Accesso scaduto', 'Accedi di nuovo all\'area cliente.'); onState(await area.status()); return }
    setError((e as Error).message)
  }, [onState, toast])

  const reload = useCallback(async () => {
    try {
      const [d, s] = await Promise.all([area.dashboard(), area.services().catch(() => null)])
      setData(d); setServices(s); setError(null)
    } catch (e) { await handle(e) }
  }, [handle])
  useEffect(() => { reload() }, [reload])

  async function logout() {
    onState(await area.logout())
    toast('Sei uscito dall\'area cliente')
  }

  if (!data) {
    return error
      ? <div className="page"><div className="box" style={{ maxWidth: 520 }}><div className="error" style={{ marginTop: 0 }}>{error}</div>
          <div style={{ display: 'flex', gap: 8, marginTop: 14 }}><button className="btn sm" onClick={reload}>Riprova</button><button className="btn line sm" onClick={logout}>Esci</button></div></div></div>
      : <div className="page muted" style={{ display: 'flex', gap: 10, alignItems: 'center' }}><ShardLoader /> Caricamento dell'area cliente…</div>
  }

  const c = data.contract
  const attention = c?.status === 'In scadenza' || c?.status === 'Scaduto'
  const live = data.interventionInProgress

  return (
    <div className="page">
      <div className="area-head">
        <div><div className="eyebrow">Area cliente</div><h2>{data.name} {data.surname}</h2>{data.companyName && <div className="muted" style={{ fontSize: 13.5 }}>{data.companyName}</div>}</div>
        <div className="area-acts">
          <button className="btn sm" onClick={() => setDialog('ticket')}>Apri un ticket</button>
          <button className="btn line sm" disabled title="In arrivo">Prenota appuntamento</button>
          <button className={`btn line sm${attention ? ' attn' : ''}`} onClick={() => setDialog('contract')}>{c ? 'Rinnovo contratto' : 'Stipula contratto'}</button>
          <button className="btn line sm" onClick={logout}>Esci</button>
        </div>
      </div>
      {error && <div className="error" style={{ marginBottom: 12 }}>{error}</div>}

      <div className="cols2 even">
        <div className="box">
          <div className="boxhead"><div className="eyebrow">Contratto di assistenza</div>{c && <span className={`chip ${CONTRACT_CHIP[c.status] ?? 'off'}`}>{c.status}</span>}</div>
          {c ? (
            <div style={{ marginTop: 10 }}>
              <b>{c.title}</b>
              <div className="muted" style={{ fontSize: 13, marginTop: 4 }}>N. {c.number} · scadenza {day(c.endDate)}</div>
              <div className="muted" style={{ fontSize: 12.5, marginTop: 8 }}>Shard Control: <b style={{ color: 'var(--text)' }}>{shardControlPlan(status)}</b></div>
            </div>
          ) : <p className="muted" style={{ margin: '10px 0 0', fontSize: 13.5 }}>Non hai ancora un contratto di assistenza attivo. Con il contratto hai anche Shard Control Pro incluso.</p>}
        </div>
        <div className="box">
          <div className="boxhead"><div className="eyebrow">Assistenza in corso</div>{live && <span className="chip warn">In corso</span>}</div>
          {live ? (
            <div style={{ marginTop: 10 }}>
              <b>Un tecnico Shard sta lavorando per te</b>
              <div className="muted" style={{ fontSize: 13, marginTop: 4 }}>Intervento n. {live.id} · iniziato il {dayTime(live.startDate)}</div>
            </div>
          ) : <p className="muted" style={{ margin: '10px 0 0', fontSize: 13.5 }}>Nessuna assistenza in corso</p>}
        </div>
      </div>

      <div className="cols2">
        <div className="box tight">
          <div className="boxhead pad"><div className="eyebrow">Ticket aperti</div><button className="btn line sm" onClick={() => setDialog('ticket')}>+ Nuovo</button></div>
          {data.openedTickets.length ? (
            <table className="tk"><thead><tr><th>N.</th><th>Categoria</th><th>Stato</th></tr></thead>
              <tbody>{data.openedTickets.map(t => <tr key={t.id}><td className="mono muted">#{t.id}</td><td>{t.summary}</td><td><TicketChip status={t.ticketStatus} /></td></tr>)}</tbody>
            </table>
          ) : <p className="muted" style={{ padding: 6, margin: 0, fontSize: 13.5 }}>Nessun ticket aperto. Hai un problema? Apri un ticket e ti ricontatteremo.</p>}
        </div>
        <div className="stack">
          <div className="box">
            <div className="eyebrow">Servizi attivi</div>
            {services?.map(s => <div className="r" key={s.name}><span>{s.name}</span><b>{s.detail}</b></div>)}
            {!services && c && c.status !== 'Scaduto' && <div className="r"><span>Contratto di assistenza</span><b>fino al {day(c.endDate)}</b></div>}
            <div className="r"><span>Shard Control</span><b>{shardControlPlan(status)}</b></div>
          </div>
          <div className="box">
            <div className="eyebrow">Collegamenti</div>
            <div style={{ display: 'grid', gap: 6, marginTop: 10, justifyItems: 'start' }}>
              <button className="btn line sm" onClick={() => setDialog('tickets')}>Storico ticket</button>
              <button className="btn line sm" onClick={() => setDialog('interventions')}>Storico assistenze</button>
              <button className="btn line sm" onClick={() => document.getElementById('area-profile')?.scrollIntoView({ behavior: 'smooth' })}>Il mio profilo e password</button>
            </div>
          </div>
        </div>
      </div>

      {data.suggestedProducts.length > 0 && (
        <div className="box" style={{ marginTop: 14 }}>
          <div className="eyebrow">Prodotti e servizi che potrebbero interessarti</div>
          <div className="sugg">
            {data.suggestedProducts.map(p => (
              <div key={p.id}><span className={`chip ${p.itemType === 1 ? 'warn' : 'off'}`}>{p.itemType === 1 ? 'Prodotto' : 'Servizio'}</span><b>{p.name}</b>{p.description && <small>{p.description}</small>}</div>
            ))}
          </div>
        </div>
      )}

      <Profile user={user} dashboard={data} onState={onState} onError={handle} />
      <p className="muted" style={{ fontSize: 12, marginTop: 12 }}>Sono le stesse informazioni del portale clienti di Shard, raggiungibile anche dal browser (es. da telefono o Mac).</p>

      {dialog === 'ticket' && <TicketDialog onClose={() => setDialog(null)} onError={handle} onSent={t => { setDialog(null); toast('Ticket aperto: ti contatteremo al più presto', `Ticket #${t.id}`); reload() }} />}
      {dialog === 'contract' && <ContractDialog hasContract={!!c} onClose={() => setDialog(null)} onError={handle} />}
      {dialog === 'tickets' && <HistoryDialog kind="tickets" onClose={() => setDialog(null)} />}
      {dialog === 'interventions' && <HistoryDialog kind="interventions" onClose={() => setDialog(null)} />}
    </div>
  )
}

function TicketDialog({ onClose, onSent, onError }: { onClose: () => void; onSent: (t: PortalTicket) => void; onError: (e: unknown) => Promise<void> }) {
  const [summary, setSummary] = useState('')
  const [description, setDescription] = useState('')
  const [urgency, setUrgency] = useState(2)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function send() {
    if (!summary) { setError('Scegli la categoria del problema'); return }
    if (!description.trim()) { setError('Descrivi il problema'); return }
    setBusy(true); setError(null)
    try { onSent(await area.openTicket(summary, description, urgency)) }
    catch (e) { if (e instanceof ApiError && e.status === 401) { onClose(); await onError(e) } else setError((e as Error).message) }
    finally { setBusy(false) }
  }

  return (
    <Modal onClose={onClose}>
      <div className="eyebrow">Area cliente</div><h3 style={{ margin: '6px 0 4px' }}>Apri un ticket</h3>
      <p className="muted" style={{ fontSize: 13, margin: 0 }}>Raccontaci il problema: lo prendiamo in carico e ti ricontattiamo al più presto.</p>
      <div className="tkform">
        <label>Di cosa si tratta? *
          <select value={summary} onChange={e => setSummary(e.target.value)}>
            <option value="" disabled>Scegli la categoria del problema</option>
            {TICKET_GROUPS.map(([g, opts]) => <optgroup key={g} label={g}>{opts.map(o => <option key={o}>{o}</option>)}</optgroup>)}
          </select>
        </label>
        <label>Descrizione del problema *
          <textarea value={description} maxLength={1000} onChange={e => setDescription(e.target.value)} placeholder="Cosa succede, da quando, su quale dispositivo, eventuali messaggi di errore…" />
          <span className="muted" style={{ fontSize: 11.5, textAlign: 'right', fontWeight: 400 }}>{description.length}/1000</span>
        </label>
        <label>Urgenza
          <select value={urgency} onChange={e => setUrgency(Number(e.target.value))}>{URGENCY.map(([v, , l]) => <option key={v} value={v}>{l}</option>)}</select>
        </label>
      </div>
      {error && <div className="error">{error}</div>}
      <div className="mfoot"><button className="btn line" onClick={onClose}>Annulla</button><button className="btn" onClick={send} disabled={busy}>{busy ? 'Invio…' : 'Invia ticket'}</button></div>
    </Modal>
  )
}

function ContractDialog({ hasContract, onClose, onError }: { hasContract: boolean; onClose: () => void; onError: (e: unknown) => Promise<void> }) {
  const toast = useToast()
  const [busy, setBusy] = useState(false)
  const what = hasContract ? 'rinnovo contratto' : 'stipula contratto'

  async function send() {
    setBusy(true)
    try { await area.contractRequest(); onClose(); toast('Richiesta inoltrata con successo', 'Shard ti contatterà per costi e modalità.') }
    catch (e) { onClose(); await onError(e) }
    finally { setBusy(false) }
  }

  return (
    <Modal onClose={onClose} width={480}>
      <div className="eyebrow">Contratto di assistenza</div><h3 style={{ margin: '6px 0 8px' }}>Richiedi {what}</h3>
      <p className="muted" style={{ fontSize: 13.5, margin: 0 }}>Vuoi inviare la richiesta di {hasContract ? 'rinnovo del contratto' : 'attivazione del contratto'}? Ti contatteremo per darti tutte le informazioni su costi e modalità.</p>
      <div className="mfoot"><button className="btn line" onClick={onClose}>Annulla</button><button className="btn" onClick={send} disabled={busy}>Invia richiesta di {what}</button></div>
    </Modal>
  )
}

function HistoryDialog({ kind, onClose }: { kind: 'tickets' | 'interventions'; onClose: () => void }) {
  const [rows, setRows] = useState<PortalTicket[] | PortalIntervention[] | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    (kind === 'tickets' ? area.tickets() : area.interventions())
      .then(setRows)
      .catch(e => setError(e instanceof ApiError && e.status === 404 ? 'Lo storico non è ancora disponibile nell\'app: lo trovi nel portale clienti dal browser.' : (e as Error).message))
  }, [kind])

  return (
    <Modal onClose={onClose} width={640}>
      <div className="eyebrow">Area cliente</div><h3 style={{ margin: '6px 0 12px' }}>{kind === 'tickets' ? 'Storico ticket' : 'Storico assistenze'}</h3>
      <div style={{ maxHeight: 420, overflow: 'auto' }}>
        {error && <p className="muted" style={{ margin: 0 }}>{error}</p>}
        {!rows && !error && <div className="muted" style={{ display: 'flex', gap: 10, alignItems: 'center' }}><ShardLoader /> Caricamento…</div>}
        {rows && rows.length === 0 && <p className="muted" style={{ margin: 0 }}>{kind === 'tickets' ? 'Nessun ticket.' : 'Nessuna assistenza.'}</p>}
        {rows && rows.length > 0 && kind === 'tickets' && (
          <table className="tk"><thead><tr><th>N.</th><th>Categoria</th><th>Urgenza</th><th>Aperto il</th><th>Stato</th></tr></thead>
            <tbody>{(rows as PortalTicket[]).map(t => (
              <tr key={t.id}><td className="mono muted">#{t.id}</td><td>{t.summary}</td><td className="muted">{URGENCY.find(u => u[0] === t.ticketUrgency)?.[1] ?? '—'}</td>
                <td className="muted">{t.creationDate ? day(t.creationDate) : '—'}</td><td><TicketChip status={t.ticketStatus} /></td></tr>
            ))}</tbody>
          </table>
        )}
        {rows && rows.length > 0 && kind === 'interventions' && (
          <>
            <table className="tk"><thead><tr><th>N.</th><th>Inizio</th><th>Durata</th><th>Ticket</th><th>Note</th></tr></thead>
              <tbody>{(rows as PortalIntervention[]).map(i => (
                <tr key={i.id}><td className="mono muted">#{i.id}</td><td>{dayTime(i.startDate)}</td><td>{duration(i.startDate, i.endDate)}</td>
                  <td className="muted">{i.ticketId ? `#${i.ticketId}` : '—'}</td><td className="muted">{i.description ?? ''}</td></tr>
              ))}</tbody>
            </table>
            <p className="muted" style={{ fontSize: 12 }}>Le assistenze sono gli interventi fatti dai tecnici Shard.</p>
          </>
        )}
      </div>
      <div className="mfoot"><button className="btn line" onClick={onClose}>Chiudi</button></div>
    </Modal>
  )
}

function Profile({ user, dashboard, onState, onError }: { user: PortalUser; dashboard: PortalDashboard; onState: (s: AreaStatus) => void; onError: (e: unknown) => Promise<void> }) {
  const toast = useToast()
  const [p, setP] = useState({ name: user.name, surname: user.surname, email: user.email, username: user.username, emailNotificationsEnabled: user.emailNotificationsEnabled })
  const [pw, setPw] = useState({ old: '', next: '', confirm: '' })
  const [profileError, setProfileError] = useState<string | null>(null)
  const [pwError, setPwError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const fail = async (e: unknown, set: (m: string) => void) => {
    if (e instanceof ApiError && e.status === 401) await onError(e)
    else set((e as Error).message)
  }

  async function saveProfile() {
    setBusy(true); setProfileError(null)
    try { onState(await area.updateProfile(p)); toast('Modifiche salvate', 'I tuoi dati sono aggiornati anche per Shard.') }
    catch (e) { await fail(e, setProfileError) }
    finally { setBusy(false) }
  }

  async function changePassword() {
    setPwError(null)
    if (pw.next.length < 6) { setPwError('La nuova password deve avere almeno 6 caratteri'); return }
    if (pw.next !== pw.confirm) { setPwError('Le due password nuove non coincidono'); return }
    setBusy(true)
    try { await area.changePassword(pw.old, pw.next); setPw({ old: '', next: '', confirm: '' }); toast('Password aggiornata', 'Usala anche per il portale dal browser.') }
    catch (e) { await fail(e, setPwError) }
    finally { setBusy(false) }
  }

  const field = (label: string, key: 'name' | 'surname' | 'email' | 'username') =>
    <label className="fld">{label}<input value={p[key]} onChange={e => setP({ ...p, [key]: e.target.value })} /></label>

  return (
    <div className="cols2 even" id="area-profile">
      <div className="box">
        <div className="eyebrow">Il mio profilo</div>
        <div className="fgrid">{field('Nome', 'name')}{field('Cognome', 'surname')}{field('Email', 'email')}{field('Username', 'username')}</div>
        <label className="check"><input type="checkbox" checked={p.emailNotificationsEnabled} onChange={e => setP({ ...p, emailNotificationsEnabled: e.target.checked })} /> Ricevi le notifiche per email</label>
        <div className="fgrid">
          <label className="fld">Ragione sociale<input value={dashboard.companyName ?? '—'} readOnly /></label>
          <label className="fld">Telefono<input value={dashboard.phone} readOnly /></label>
        </div>
        <small className="muted" style={{ display: 'block', marginTop: 6, fontSize: 11.5 }}>Per cambiare ragione sociale o telefono scrivi a Shard.</small>
        {profileError && <div className="error">{profileError}</div>}
        <button className="btn sm" style={{ marginTop: 12 }} onClick={saveProfile} disabled={busy}>Salva modifiche</button>
      </div>
      <div className="box">
        <div className="eyebrow">Password</div>
        <div className="fgrid one">
          <label className="fld">Password attuale<input type="password" value={pw.old} onChange={e => setPw({ ...pw, old: e.target.value })} autoComplete="current-password" /></label>
          <label className="fld">Nuova password<input type="password" value={pw.next} onChange={e => setPw({ ...pw, next: e.target.value })} autoComplete="new-password" /></label>
          <label className="fld">Conferma nuova password<input type="password" value={pw.confirm} onChange={e => setPw({ ...pw, confirm: e.target.value })} autoComplete="new-password" /></label>
        </div>
        {pwError && <div className="error">{pwError}</div>}
        <button className="btn sm" style={{ marginTop: 12 }} onClick={changePassword} disabled={busy || !pw.old || !pw.next}>Cambia password</button>
      </div>
    </div>
  )
}
