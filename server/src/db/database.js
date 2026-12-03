import { randomUUID } from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { DatabaseSync } from 'node:sqlite';

export class SqliteDatabase extends DatabaseSync {
  pragma(statement) {
    this.exec(`PRAGMA ${statement}`);
  }

  transaction(fn) {
    return (...args) => {
      this.exec('BEGIN');
      try {
        const result = fn(...args);
        this.exec('COMMIT');
        return result;
      } catch (error) {
        try {
          this.exec('ROLLBACK');
        } catch {
          // Ignore rollback failure if the transaction is already closed.
        }
        throw error;
      }
    };
  }
}

const SCHEMA = `
CREATE TABLE IF NOT EXISTS patients (
  id                TEXT PRIMARY KEY,
  alias             TEXT NOT NULL UNIQUE COLLATE NOCASE,
  notes             TEXT NOT NULL DEFAULT '',
  conditions        TEXT NOT NULL DEFAULT '[]',
  conditions_other  TEXT NOT NULL DEFAULT '',
  eligibility       TEXT NOT NULL DEFAULT 'pending',
  eligibility_notes TEXT NOT NULL DEFAULT '',
  age_range         TEXT NOT NULL DEFAULT '',
  vr_experience     TEXT NOT NULL DEFAULT '',
  baseline_fear     INTEGER,
  created_at        INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS sessions (
  id            TEXT PRIMARY KEY,
  patient_alias TEXT NOT NULL,
  started_at    INTEGER NOT NULL,
  ended_at      INTEGER
);

CREATE TABLE IF NOT EXISTS events (
  id         INTEGER PRIMARY KEY AUTOINCREMENT,
  session_id TEXT REFERENCES sessions(id),
  ts         INTEGER NOT NULL,
  source     TEXT NOT NULL,
  type       TEXT NOT NULL,
  payload    TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS suds_responses (
  id          TEXT PRIMARY KEY,
  session_id  TEXT REFERENCES sessions(id),
  answered_at INTEGER NOT NULL,
  received_at INTEGER NOT NULL,
  value       INTEGER NOT NULL,
  level       INTEGER NOT NULL,
  scene       TEXT NOT NULL,
  trigger     TEXT NOT NULL,
  queued      INTEGER NOT NULL DEFAULT 0,
  height      REAL,
  wind        REAL,
  sway        REAL,
  fog         REAL,
  sound       REAL
);

CREATE INDEX IF NOT EXISTS idx_events_session ON events(session_id, ts);
CREATE INDEX IF NOT EXISTS idx_suds_session ON suds_responses(session_id, answered_at);
`;

export function openDatabase(filePath) {
  if (filePath !== ':memory:') fs.mkdirSync(path.dirname(filePath), { recursive: true });
  const db = new SqliteDatabase(filePath);
  db.pragma('journal_mode = WAL');
  db.pragma('foreign_keys = ON');
  db.exec(SCHEMA);
  migratePatientColumns(db);
  linkSessionsToPatients(db);
  return db;
}

const PATIENT_COLUMN_MIGRATIONS = [
  ['conditions', "TEXT NOT NULL DEFAULT '[]'"],
  ['conditions_other', "TEXT NOT NULL DEFAULT ''"],
  ['eligibility', "TEXT NOT NULL DEFAULT 'pending'"],
  ['eligibility_notes', "TEXT NOT NULL DEFAULT ''"],
  ['age_range', "TEXT NOT NULL DEFAULT ''"],
  ['vr_experience', "TEXT NOT NULL DEFAULT ''"],
  ['baseline_fear', 'INTEGER'],
];

/** Adds clinical screening columns to databases created before patient screening existed. Idempotent. */
function migratePatientColumns(db) {
  const existing = new Set(db.prepare('PRAGMA table_info(patients)').all().map((column) => column.name));
  for (const [name, definition] of PATIENT_COLUMN_MIGRATIONS) {
    if (!existing.has(name)) {
      db.exec(`ALTER TABLE patients ADD COLUMN ${name} ${definition}`);
    }
  }
}

/**
 * Sessions point to a registered patient. Databases created before the patient registry only stored
 * the alias, so each distinct alias becomes a patient and its sessions are linked to it. Idempotent.
 */
function linkSessionsToPatients(db) {
  const columns = db.prepare('PRAGMA table_info(sessions)').all().map((column) => column.name);
  if (!columns.includes('patient_id')) {
    db.exec('ALTER TABLE sessions ADD COLUMN patient_id TEXT REFERENCES patients(id)');
  }
  db.exec('CREATE INDEX IF NOT EXISTS idx_sessions_patient ON sessions(patient_id, started_at)');

  const orphans = db.prepare(`
    SELECT patient_alias AS alias, MIN(started_at) AS first_started_at
    FROM sessions WHERE patient_id IS NULL GROUP BY patient_alias COLLATE NOCASE`).all();
  if (!orphans.length) return;

  const findPatient = db.prepare('SELECT id FROM patients WHERE alias = ?');
  const insertPatient = db.prepare('INSERT INTO patients (id, alias, created_at) VALUES (?, ?, ?)');
  const linkSessions = db.prepare('UPDATE sessions SET patient_id = ? WHERE patient_id IS NULL AND patient_alias = ? COLLATE NOCASE');
  db.transaction(() => {
    for (const { alias, first_started_at: firstStartedAt } of orphans) {
      let id = findPatient.get(alias)?.id;
      if (!id) {
        id = randomUUID();
        insertPatient.run(id, alias, firstStartedAt);
      }
      linkSessions.run(id, alias);
    }
  })();
}
