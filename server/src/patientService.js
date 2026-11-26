import { ProtocolError, sanitizeAlias, sanitizeNotes } from './protocol.js';
import { summarize } from './sessionService.js';

/** Patient registry: registration, notes and the history of sessions of each patient. */
export class PatientService {
  constructor({ patients, sessions }) {
    this.patients = patients;
    this.sessions = sessions;
  }

  list() {
    return this.patients.list();
  }

  register({ alias, notes } = {}) {
    const clean = sanitizeAlias(alias);
    if (this.patients.findByAlias(clean)) {
      throw new ProtocolError('duplicate_alias', `Ya hay un paciente registrado con el alias «${clean}».`);
    }
    return this.patients.create({ alias: clean, notes: sanitizeNotes(notes) });
  }

  updateNotes(id, notes) {
    if (!this.patients.findById(id)) throw new ProtocolError('unknown_patient', 'El paciente no está registrado.');
    return this.patients.updateNotes(id, sanitizeNotes(notes));
  }

  /** The patient with every session (oldest first) and its summary, ready for the history view. */
  history(id) {
    const patient = this.patients.findById(id);
    if (!patient) return null;
    const sessions = this.sessions.listPatientSessions(id).map((session) => ({
      ...session,
      summary: summarize(session, this.sessions.listSudsResponses(session.id)),
    }));
    return { patient, sessions };
  }
}
