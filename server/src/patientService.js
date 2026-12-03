import { ProtocolError, sanitizeAlias, sanitizeNotes } from './protocol.js';
import { summarize } from './sessionService.js';

/** Patient registry: registration, notes and the history of sessions of each patient. */
export class PatientService {
  /** onRename(patient) lets the live session pick up the new alias. */
  constructor({ patients, sessions, onRename = () => {} }) {
    this.patients = patients;
    this.sessions = sessions;
    this.onRename = onRename;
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

  /** Changes the alias and/or the notes. Fields that are not sent stay as they are. */
  update(id, { alias, notes } = {}) {
    let patient = this.patients.findById(id);
    if (!patient) throw new ProtocolError('unknown_patient', 'El paciente no está registrado.');

    if (alias !== undefined) {
      const clean = sanitizeAlias(alias);
      const owner = this.patients.findByAlias(clean);
      if (owner && owner.id !== id) {
        throw new ProtocolError('duplicate_alias', `Ya hay un paciente registrado con el alias «${clean}».`);
      }
      if (clean !== patient.alias) {
        patient = this.patients.rename(id, clean);
        this.onRename(patient);
      }
    }
    if (notes !== undefined) patient = this.patients.updateNotes(id, sanitizeNotes(notes));
    return patient;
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
