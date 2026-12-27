import { useState, type FormEvent } from 'react'
import { ApiError, area, type AreaStatus, type PortalUser } from '../api'
import { useToast } from '../components/ui'
import { initials } from '../user'

/** Profilo dell'utente dell'area cliente, come la pagina Profilo di GestioPro. */
export default function Profile({ user, onAreaState, goArea }: { user: PortalUser | null; onAreaState: (s: AreaStatus) => void; goArea: () => void }) {
  if (!user) {
    return (
      <div className="page">
        <div className="ph"><div><div className="eyebrow">Area cliente</div><h2>Profilo utente</h2></div></div>
        <div className="box" style={{ maxWidth: 520 }}>
          <p className="muted" style={{ margin: 0 }}>Accedi all'area cliente per vedere e modificare il tuo profilo.</p>
          <button className="btn sm" style={{ marginTop: 14 }} onClick={goArea}>Vai all'area cliente</button>
        </div>
      </div>
    )
  }
  // key: se cambia utente i campi ripartono dai suoi dati
  return <ProfileForms key={user.id} user={user} onAreaState={onAreaState} />
}

function ProfileForms({ user, onAreaState }: { user: PortalUser; onAreaState: (s: AreaStatus) => void }) {
  const toast = useToast()
  const [p, setP] = useState({ name: user.name, surname: user.surname, email: user.email, username: user.username, emailNotificationsEnabled: user.emailNotificationsEnabled })
  const [pw, setPw] = useState({ old: '', next: '', confirm: '' })
  const [infoError, setInfoError] = useState<string | null>(null)
  const [pwError, setPwError] = useState<string | null>(null)
  const [savingInfo, setSavingInfo] = useState(false)
  const [savingPw, setSavingPw] = useState(false)

  // accesso scaduto: si torna alla schermata di accesso
  const fail = async (e: unknown, set: (m: string) => void) => {
    if (e instanceof ApiError && e.status === 401) { toast('Accesso scaduto', "Accedi di nuovo all'area cliente."); onAreaState(await area.status()) }
    else set((e as Error).message)
  }

  async function saveInfo(e: FormEvent) {
    e.preventDefault()
    setSavingInfo(true); setInfoError(null)
    try { onAreaState(await area.updateProfile(p)); toast('Modifiche salvate', 'I tuoi dati sono aggiornati anche per Shard.') }
    catch (err) { await fail(err, setInfoError) }
    finally { setSavingInfo(false) }
  }

  async function savePassword(e: FormEvent) {
    e.preventDefault()
    setPwError(null)
    if (pw.next.length < 6) { setPwError('La nuova password deve avere almeno 6 caratteri'); return }
    if (pw.next !== pw.confirm) { setPwError('Le due password nuove non coincidono'); return }
    setSavingPw(true)
    try { await area.changePassword(pw.old, pw.next); setPw({ old: '', next: '', confirm: '' }); toast('Password aggiornata', 'Usala dal prossimo accesso all\'area cliente.') }
    catch (err) { await fail(err, setPwError) }
    finally { setSavingPw(false) }
  }

  const field = (label: string, key: 'name' | 'surname' | 'email' | 'username', required = true) => (
    <label className="fld"><span>{label}{required && <span className="req"> *</span>}</span>
      <input value={p[key]} onChange={e => setP({ ...p, [key]: e.target.value })} type={key === 'email' ? 'email' : 'text'} required={required} />
    </label>
  )

  return (
    <div className="page">
      <div className="ph"><div><div className="eyebrow">Area cliente</div><h2>Profilo utente</h2></div></div>
      <div className="profile-layout">
        <div className="profile-hero">
          <div className="avatar">{initials(user)}</div>
          <div style={{ flex: 1, minWidth: 0 }}>
            <div className="fullname">{user.name} {user.surname}</div>
            <div className="uname">@{user.username}</div>
            <div className="muted" style={{ fontSize: 13 }}>{user.email}</div>
          </div>
          {user.createdDate && <div className="muted since">Cliente dal {new Date(user.createdDate).toLocaleDateString('it-IT')}</div>}
        </div>

        <form className="pcard" onSubmit={saveInfo}>
          <div className="pcard-h">Informazioni personali</div>
          <div className="pcard-b">
            <div className="fgrid">{field('Nome', 'name')}{field('Cognome', 'surname')}{field('Email', 'email')}{field('Username', 'username')}</div>
            <div style={{ marginTop: 14, fontSize: 12.5 }}>Preferenze notifiche</div>
            <label className="check" style={{ marginTop: 6 }}><input type="checkbox" checked={p.emailNotificationsEnabled} onChange={e => setP({ ...p, emailNotificationsEnabled: e.target.checked })} /> Ricevi le notifiche anche per email</label>
            {infoError && <div className="error">{infoError}</div>}
          </div>
          <div className="pcard-f"><button type="submit" className="btn sm" disabled={savingInfo}>{savingInfo ? 'Salvataggio…' : 'Salva modifiche'}</button></div>
        </form>

        <form className="pcard" onSubmit={savePassword}>
          <div className="pcard-h">Sicurezza</div>
          <div className="pcard-b">
            <div className="fgrid three">
              <label className="fld">Password attuale<input type="password" value={pw.old} onChange={e => setPw({ ...pw, old: e.target.value })} autoComplete="current-password" /></label>
              <label className="fld">Nuova password<input type="password" value={pw.next} onChange={e => setPw({ ...pw, next: e.target.value })} autoComplete="new-password" /></label>
              <label className="fld">Conferma nuova password<input type="password" value={pw.confirm} onChange={e => setPw({ ...pw, confirm: e.target.value })} autoComplete="new-password" /></label>
            </div>
            <p className="muted" style={{ fontSize: 12, margin: '10px 0 0' }}>Almeno 6 caratteri. Serve per accedere all'area cliente.</p>
            {pwError && <div className="error">{pwError}</div>}
          </div>
          <div className="pcard-f"><button type="submit" className="btn sm" disabled={savingPw || !pw.old || !pw.next}>{savingPw ? 'Aggiornamento…' : 'Cambia password'}</button></div>
        </form>
      </div>
    </div>
  )
}
