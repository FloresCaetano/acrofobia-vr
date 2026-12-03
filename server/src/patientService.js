import {
  ProtocolError,
  sanitizeAgeRange,
  sanitizeAlias,
  sanitizeBaselineFear,
  sanitizeConditions,
  sanitizeConditionsOther,
  sanitizeEligibility,
  sanitizeEligibilityNotes,
  sanitizeNotes,
  sanitizeVrExperience,
} from './protocol.js';
import { summarize } from './sessionService.js';

/** Patient registry: registration, clinical screening, notes, editing, deletion and session history. */
export class PatientService {
  constructor({ patients, sessions }) {
    this.patients = patients;
    this.sessions = sessions;
  }

  list() {
    return this.patients.list();
  }

  register(payload = {}) {
    const cleanAlias = sanitizeAlias(payload.alias);
    if (this.patients.findByAlias(cleanAlias)) {
      throw new ProtocolError('duplicate_alias', `Ya hay un paciente registrado con el alias «${cleanAlias}».`);
    }
    return this.patients.create({
      alias: cleanAlias,
      notes: sanitizeNotes(payload.notes),
      conditions: sanitizeConditions(payload.conditions),
      conditionsOther: sanitizeConditionsOther(payload.conditionsOther),
      eligibility: sanitizeEligibility(payload.eligibility),
      eligibilityNotes: sanitizeEligibilityNotes(payload.eligibilityNotes),
      ageRange: sanitizeAgeRange(payload.ageRange),
      vrExperience: sanitizeVrExperience(payload.vrExperience),
      baselineFear: sanitizeBaselineFear(payload.baselineFear),
    });
  }

  update(id, payload = {}) {
    const existing = this.patients.findById(id);
    if (!existing) throw new ProtocolError('unknown_patient', 'El paciente no está registrado.');

    const has = (key) => Object.prototype.hasOwnProperty.call(payload, key);
    const alias = has('alias') ? sanitizeAlias(payload.alias) : existing.alias;
    if (alias.toLowerCase() !== existing.alias.toLowerCase()) {
      const duplicate = this.patients.findByAlias(alias);
      if (duplicate && duplicate.id !== id) {
        throw new ProtocolError('duplicate_alias', `Ya hay un paciente registrado con el alias «${alias}».`);
      }
    }

    return this.patients.update(id, {
      alias,
      notes: has('notes') ? sanitizeNotes(payload.notes) : existing.notes,
      conditions: has('conditions') ? sanitizeConditions(payload.conditions) : existing.conditions,
      conditionsOther: has('conditionsOther') ? sanitizeConditionsOther(payload.conditionsOther) : existing.conditionsOther,
      eligibility: has('eligibility') ? sanitizeEligibility(payload.eligibility) : existing.eligibility,
      eligibilityNotes: has('eligibilityNotes') ? sanitizeEligibilityNotes(payload.eligibilityNotes) : existing.eligibilityNotes,
      ageRange: has('ageRange') ? sanitizeAgeRange(payload.ageRange) : existing.ageRange,
      vrExperience: has('vrExperience') ? sanitizeVrExperience(payload.vrExperience) : existing.vrExperience,
      baselineFear: has('baselineFear') ? sanitizeBaselineFear(payload.baselineFear) : existing.baselineFear,
    });
  }

  updateNotes(id, notes) {
    return this.update(id, { notes });
  }

  remove(id, activeSession = null) {
    const existing = this.patients.findById(id);
    if (!existing) throw new ProtocolError('unknown_patient', 'El paciente no está registrado.');
    if (activeSession?.patientId === id) {
      throw new ProtocolError('active_session', 'No se puede eliminar un paciente mientras tiene una sesión en curso.');
    }
    this.patients.delete(id);
    return { deleted: true, id };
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
