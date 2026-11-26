import { randomUUID } from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import Database from 'better-sqlite3';

const SCHEMA = `
CREATE TABLE IF NOT EXISTS patients (
  id         TEXT PRIMARY KEY,
  alias      TEXT NOT NULL UNIQUE COLLATE NOCASE,
  notes      TEXT NOT NULL DEFAULT '',
  created_at INTEGER NOT NULL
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
  const db = new Database(filePath);
  db.pragma('journal_mode = WAL');
  db.pragma('foreign_keys = ON');
  db.exec(SCHEMA);
  linkSessionsToPatients(db);
  return db;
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
