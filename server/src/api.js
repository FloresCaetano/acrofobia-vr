import express from 'express';
import { sessionToCsv } from './csv.js';
import { ProtocolError } from './protocol.js';

const STATUS_BY_CODE = { invalid_payload: 400, duplicate_alias: 409, active_session: 409, unknown_patient: 404 };

export function createApiRouter({ repository, sessions, patients }) {
  const router = express.Router();
  router.use(express.json({ limit: '16kb' }));

  // ---------- Pacientes ----------

  router.get('/patients', (_req, res) => {
    res.json(patients.list());
  });

  router.post('/patients', (req, res) => {
    res.status(201).json(patients.register(req.body ?? {}));
  });

  router.get('/patients/:id', (req, res) => {
    const history = patients.history(req.params.id);
    if (!history) return res.status(404).json({ error: 'Paciente no encontrado.' });
    res.json(history);
  });

  router.patch('/patients/:id', (req, res) => {
    const updated = patients.update(req.params.id, req.body ?? {});
    if (sessions.active?.patientId === updated.id) {
      sessions.active.patientAlias = updated.alias;
    }
    res.json(updated);
  });

  router.delete('/patients/:id', (req, res) => {
    res.json(patients.remove(req.params.id, sessions.active));
  });

  // ---------- Sesiones ----------

  router.get('/sessions', (_req, res) => {
    res.json(repository.listSessions());
  });

  router.get('/sessions/:id', (req, res) => {
    const details = sessions.details(req.params.id);
    if (!details) return res.status(404).json({ error: 'Sesión no encontrada.' });
    res.json(details);
  });

  router.get('/sessions/:id/export.csv', (req, res) => {
    const details = sessions.details(req.params.id);
    if (!details) return res.status(404).json({ error: 'Sesión no encontrada.' });

    const date = new Date(details.session.startedAt).toISOString().slice(0, 10);
    const alias = details.session.patientAlias.replace(/[^\p{L}\p{N}_-]+/gu, '_');
    res.setHeader('Content-Type', 'text/csv; charset=utf-8');
    res.setHeader('Content-Disposition', `attachment; filename="sesion_${alias}_${date}.csv"`);
    res.send(sessionToCsv(details));
  });

  // Validation errors become 4xx with a message the console can show as is.
  router.use((error, _req, res, next) => {
    if (error instanceof ProtocolError) {
      return res.status(STATUS_BY_CODE[error.code] ?? 400).json({ error: error.message, code: error.code });
    }
    if (error.type === 'entity.parse.failed') return res.status(400).json({ error: 'El cuerpo no es JSON válido.' });
    next(error);
  });

  return router;
}
