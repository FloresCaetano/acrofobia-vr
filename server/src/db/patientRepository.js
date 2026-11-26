import { randomUUID } from 'node:crypto';

/** Data access for the patient registry. Patients are identified by an alias only, never by their real name. */
export class PatientRepository {
  constructor(db) {
    this.statements = {
      insert: db.prepare('INSERT INTO patients (id, alias, notes, created_at) VALUES (?, ?, ?, ?)'),
      findById: db.prepare('SELECT * FROM patients WHERE id = ?'),
      findByAlias: db.prepare('SELECT * FROM patients WHERE alias = ?'),
      updateNotes: db.prepare('UPDATE patients SET notes = ? WHERE id = ?'),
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
