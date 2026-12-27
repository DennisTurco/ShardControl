import type { PortalUser } from './api'

/** Iniziali dell'utente per l'avatar (come in GestioPro). */
export const initials = (u: PortalUser) => `${u.name?.[0] ?? ''}${u.surname?.[0] ?? ''}`.toUpperCase() || 'U'
