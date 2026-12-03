import { randomUUID } from 'node:crypto';

/** Data access for the patient registry. Patients are identified by an alias only, never by their real name. */
export class PatientRepository {
  constructor(db) {
    this.db = db;
    this.statements = {
      insert: db.prepare(`
        INSERT INTO patients (
          id, alias, notes, conditions, conditions_other, eligibility, eligibility_notes,
          age_range, vr_experience, baseline_fear, created_at
        ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`),
      findById: db.prepare('SELECT * FROM patients WHERE id = ?'),
      findByAlias: db.prepare('SELECT * FROM patients WHERE alias = ?'),
      update: db.prepare(`
        UPDATE patients
        SET alias = @alias,
            notes = @notes,
            conditions = @conditions,
            conditions_other = @conditionsOther,
            eligibility = @eligibility,
            eligibility_notes = @eligibilityNotes,
            age_range = @ageRange,
            vr_experience = @vrExperience,
            baseline_fear = @baselineFear
        WHERE id = @id`),
      updateSessionAlias: db.prepare('UPDATE sessions SET patient_alias = ? WHERE patient_id = ?'),
      updateNotes: db.prepare('UPDATE patients SET notes = ? WHERE id = ?'),
      deleteSudsByPatient: db.prepare('DELETE FROM suds_responses WHERE session_id IN (SELECT id FROM sessions WHERE patient_id = ?)'),
      deleteEventsByPatient: db.prepare('DELETE FROM events WHERE session_id IN (SELECT id FROM sessions WHERE patient_id = ?)'),
      deleteSessionsByPatient: db.prepare('DELETE FROM sessions WHERE patient_id = ?'),
      deletePatient: db.prepare('DELETE FROM patients WHERE id = ?'),
      list: db.prepare(`
        SELECT p.*,
               COUNT(s.id) AS session_count,
               MAX(s.started_at) AS last_session_at,
               (SELECT MAX(r.level) FROM suds_responses r JOIN sessions s2 ON s2.id = r.session_id
                WHERE s2.patient_id = p.id) AS max_level
        FROM patients p LEFT JOIN sessions s ON s.patient_id = p.id
        GROUP BY p.id
        ORDER BY COALESCE(MAX(s.started_at), p.created_at) DESC`),
    };
  }

  create({
    alias,
    notes = '',
    conditions = [],
    conditionsOther = '',
    eligibility = 'pending',
    eligibilityNotes = '',
    ageRange = '',
    vrExperience = '',
    baselineFear = null,
  }, createdAt = Date.now()) {
    const id = randomUUID();
    this.statements.insert.run(
      id,
      alias,
      notes,
      JSON.stringify(conditions),
      conditionsOther,
      eligibility,
      eligibilityNotes,
      ageRange,
      vrExperience,
      baselineFear,
      createdAt,
    );
    return this.findById(id);
  }

  findById(id) {
    return mapPatient(this.statements.findById.get(id));
  }

  findByAlias(alias) {
    return mapPatient(this.statements.findByAlias.get(alias));
  }

  update(id, fields) {
    const runUpdate = this.db.transaction((patientId, data) => {
      const existing = this.statements.findById.get(patientId);
      if (!existing) return null;
      this.statements.update.run({
        id: patientId,
        alias: data.alias,
        notes: data.notes,
        conditions: JSON.stringify(data.conditions),
        conditionsOther: data.conditionsOther,
        eligibility: data.eligibility,
        eligibilityNotes: data.eligibilityNotes,
        ageRange: data.ageRange,
        vrExperience: data.vrExperience,
        baselineFear: data.baselineFear,
      });
      if (data.alias !== existing.alias) {
        this.statements.updateSessionAlias.run(data.alias, patientId);
      }
      return this.findById(patientId);
    });
    return runUpdate(id, fields);
  }

  updateNotes(id, notes) {
    this.statements.updateNotes.run(notes, id);
    return this.findById(id);
  }

  delete(id) {
    const runDelete = this.db.transaction((patientId) => {
      this.statements.deleteSudsByPatient.run(patientId);
      this.statements.deleteEventsByPatient.run(patientId);
      this.statements.deleteSessionsByPatient.run(patientId);
      return this.statements.deletePatient.run(patientId).changes > 0;
    });
    return runDelete(id);
  }

  list() {
    return this.statements.list.all().map((row) => ({
      ...mapPatient(row),
      sessionCount: row.session_count,
      lastSessionAt: row.last_session_at ?? null,
      maxLevel: row.max_level ?? null,
    }));
  }
}

function parseConditions(raw) {
  if (!raw) return [];
  try {
    const parsed = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
}

function mapPatient(row) {
  if (!row) return null;
  return {
    id: row.id,
    alias: row.alias,
    notes: row.notes,
    conditions: parseConditions(row.conditions),
    conditionsOther: row.conditions_other ?? '',
    eligibility: row.eligibility ?? 'pending',
    eligibilityNotes: row.eligibility_notes ?? '',
    ageRange: row.age_range ?? '',
    vrExperience: row.vr_experience ?? '',
    baselineFear: row.baseline_fear ?? null,
    createdAt: row.created_at,
  };
}
