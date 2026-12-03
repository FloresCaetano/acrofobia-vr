import { randomUUID } from 'node:crypto';

/** Data access for the patient registry. Patients are identified by an alias only, never by their real name. */
export class PatientRepository {
  constructor(db) {
    this.db = db;
    this.statements = {
      insert: db.prepare('INSERT INTO patients (id, alias, notes, created_at) VALUES (?, ?, ?, ?)'),
      findById: db.prepare('SELECT * FROM patients WHERE id = ?'),
      findByAlias: db.prepare('SELECT * FROM patients WHERE alias = ?'),
      updateNotes: db.prepare('UPDATE patients SET notes = ? WHERE id = ?'),
      updateAlias: db.prepare('UPDATE patients SET alias = ? WHERE id = ?'),
      updateSessionAliases: db.prepare('UPDATE sessions SET patient_alias = ? WHERE patient_id = ?'),
      // The session.start event keeps a copy of the alias too, and it ends up in the CSV.
      updateEventAliases: db.prepare(`
        UPDATE events SET payload = json_set(payload, '$.patientAlias', ?)
        WHERE type = 'session.start' AND json_extract(payload, '$.patientAlias') IS NOT NULL
          AND session_id IN (SELECT id FROM sessions WHERE patient_id = ?)`),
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

  create({ alias, notes = '' }, createdAt = Date.now()) {
    const id = randomUUID();
    this.statements.insert.run(id, alias, notes, createdAt);
    return this.findById(id);
  }

  findById(id) {
    return mapPatient(this.statements.findById.get(id));
  }

  /**
   * Renames a patient everywhere the alias was copied (its sessions and their start events), in one
   * transaction. That way a real name typed by mistake does not survive in old sessions or exports.
   */
  rename(id, alias) {
    this.renameAll ??= this.db.transaction((patientId, newAlias) => {
      this.statements.updateAlias.run(newAlias, patientId);
      this.statements.updateSessionAliases.run(newAlias, patientId);
      this.statements.updateEventAliases.run(newAlias, patientId);
    });
    this.renameAll(id, alias);
    return this.findById(id);
  }

  findByAlias(alias) {
    return mapPatient(this.statements.findByAlias.get(alias));
  }

  updateNotes(id, notes) {
    this.statements.updateNotes.run(notes, id);
    return this.findById(id);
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

function mapPatient(row) {
  if (!row) return null;
  return { id: row.id, alias: row.alias, notes: row.notes, createdAt: row.created_at };
}
