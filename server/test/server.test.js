import { test, before, after } from 'node:test';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import assert from 'node:assert/strict';
import http from 'node:http';
import express from 'express';
import { WebSocketServer } from 'ws';
import { openDatabase } from '../src/db/database.js';
import { SessionRepository } from '../src/db/sessionRepository.js';
import { PatientRepository } from '../src/db/patientRepository.js';
import { SessionService } from '../src/sessionService.js';
import { PatientService } from '../src/patientService.js';
import { Hub } from '../src/hub.js';
import { createApiRouter } from '../src/api.js';
import { normalizeCommand, ProtocolError } from '../src/protocol.js';
import { computeLinearRegression } from '../public/regression.js';
import { seedDemoData } from '../../tools/simulate-therapy.js';

let server;
let baseUrl;

before(async () => {
  const db = openDatabase(':memory:');
  const repository = new SessionRepository(db);
  const patientRepository = new PatientRepository(db);
  const sessions = new SessionService(repository, patientRepository);
  const patients = new PatientService({ patients: patientRepository, sessions: repository });
  const app = express();
  app.use('/api', createApiRouter({ repository, sessions, patients }));
  server = http.createServer(app);
  new Hub({ wss: new WebSocketServer({ server }), sessions, log: { info() {}, warn() {}, error() {} } });
  await new Promise((resolve) => server.listen(0, resolve));
  baseUrl = `localhost:${server.address().port}`;
});

after(() => new Promise((resolve) => server.close(resolve)));

/** Small test client: collects every message and lets the test wait for a given type. */
function client(role, extra = {}) {
  const socket = new WebSocket(`ws://${baseUrl}`);
  const messages = [];
  const waiters = [];
  socket.addEventListener('message', (event) => {
    const message = JSON.parse(event.data);
    messages.push(message);
    for (const waiter of [...waiters]) {
      if (waiter.type === message.type && waiter.match(message)) {
        waiters.splice(waiters.indexOf(waiter), 1);
        waiter.resolve(message);
      }
    }
  });
  const ready = new Promise((resolve) => socket.addEventListener('open', resolve));
  const api = {
    socket,
    messages,
    async send(type, payload = {}) {
      await ready;
      socket.send(JSON.stringify({ type, payload, ts: Date.now() }));
    },
    next(type, match = () => true) {
      const existing = messages.find((message) => message.type === type && match(message));
      if (existing) return Promise.resolve(existing);
      return new Promise((resolve, reject) => {
        waiters.push({ type, match, resolve });
        setTimeout(() => reject(new Error(`Timeout esperando ${type}`)), 3000);
      });
    },
    close: () => new Promise((resolve) => {
      socket.addEventListener('close', () => setTimeout(resolve, 50));
      socket.close();
    }),
  };
  api.send('hello', { role, ...extra });
  return api;
}

test('normalizeCommand recorta los valores y rechaza estímulos desconocidos', () => {
  assert.deepEqual(normalizeCommand('stimulus.set', { stimulus: 'wind', value: 140 }), { stimulus: 'wind', value: 100 });
  assert.deepEqual(normalizeCommand('suds.config', { intervalSeconds: 2 }), { intervalSeconds: 5 });
  assert.throws(() => normalizeCommand('stimulus.set', { stimulus: 'rain', value: 1 }), ProtocolError);
  assert.throws(() => normalizeCommand('level.set', { level: 9 }), ProtocolError);
});

test('flujo completo: sesión, comandos, SUDS con confirmación y exportación CSV', async () => {
  const vr = client('vr', { client: 'test-vr', levels: [{ number: 1, name: 'La orilla' }] });
  await vr.next('hello');
  const console_ = client('console');
  const hello = await console_.next('hello');
  assert.equal(hello.payload.vr.client, 'test-vr');

  await console_.send('session.start', { patientAlias: '  Paciente   A ' });
  const started = await console_.next('session.start');
  assert.equal(started.payload.patientAlias, 'Paciente A');
  await vr.next('session.start');

  await console_.send('level.set', { level: 2 });
  assert.deepEqual((await vr.next('level.set')).payload, { level: 2 });

  await vr.send('state.update', { scene: 'acrophobia', level: 2, stimuli: {}, targets: {} });
  assert.equal((await console_.next('state.update')).payload.level, 2);

  const answer = { id: 'abc', value: 64, level: 2, scene: 'acrophobia', trigger: 'auto', answeredAt: Date.now(), stimuli: { height: 45 } };
  await vr.send('suds.response', answer);
  assert.equal((await vr.next('suds.ack')).payload.id, 'abc');
  assert.equal((await console_.next('suds.response')).payload.value, 64);

  // A duplicate (resent after a reconnection) is acknowledged but not stored or forwarded twice.
  await vr.send('suds.response', answer);
  await new Promise((resolve) => setTimeout(resolve, 100));
  assert.equal(console_.messages.filter((message) => message.type === 'suds.response').length, 1);

  await console_.send('session.end');
  const ended = await console_.next('session.end');
  assert.equal(ended.payload.summary.sudsCount, 1);
  assert.equal(ended.payload.summary.sudsPeak, 64);

  const bytes = Buffer.from(await (await fetch(`http://${baseUrl}/api/sessions/${started.payload.id}/export.csv`)).arrayBuffer());
  assert.deepEqual([...bytes.subarray(0, 3)], [0xef, 0xbb, 0xbf], 'UTF-8 BOM so Excel detects the encoding');
  const csv = bytes.toString('utf8');
  assert.match(csv, /^﻿tipo;fecha_hora/);
  assert.match(csv, /suds;[^\n]*;2;acrophobia;64;45/);
  assert.match(csv, /level\.set;console/);

  await vr.close();
  await console_.close();
});

test('los comandos sin VR conectada devuelven vr_offline', async () => {
  const console_ = client('console');
  await console_.next('hello');
  await console_.send('calm.trigger');
  const error = await console_.next('error');
  assert.equal(error.payload.code, 'vr_offline');
  await console_.close();
});

test('una segunda VR reemplaza a la primera con el código 4000', async () => {
  const first = client('vr');
  await first.next('hello');
  const closed = new Promise((resolve) => first.socket.addEventListener('close', (event) => resolve(event.code)));
  const second = client('vr');
  await second.next('hello');
  assert.equal(await closed, 4000);
  await second.close();
});

const api = (pathname, options = {}) => fetch(`http://${baseUrl}/api${pathname}`, {
  ...options,
  headers: { 'Content-Type': 'application/json' },
  body: options.body && JSON.stringify(options.body),
});

test('registro de pacientes: alias único sin distinguir mayúsculas, notas y validación', async () => {
  const created = await api('/patients', { method: 'POST', body: { alias: '  Paciente   B ', notes: ' Miedo a los balcones. ' } });
  assert.equal(created.status, 201);
  const patient = await created.json();
  assert.equal(patient.alias, 'Paciente B');
  assert.equal(patient.notes, 'Miedo a los balcones.');

  const duplicate = await api('/patients', { method: 'POST', body: { alias: 'paciente b' } });
  assert.equal(duplicate.status, 409);
  assert.match((await duplicate.json()).error, /Ya hay un paciente/);
  assert.equal((await api('/patients', { method: 'POST', body: { alias: '   ' } })).status, 400);

  const updated = await (await api(`/patients/${patient.id}`, { method: 'PATCH', body: { notes: 'Mejora en el nivel 2.' } })).json();
  assert.equal(updated.notes, 'Mejora en el nivel 2.');
  assert.equal((await api('/patients/no-existe', { method: 'PATCH', body: { notes: 'x' } })).status, 404);

  const listed = (await (await api('/patients')).json()).find((item) => item.id === patient.id);
  assert.equal(listed.sessionCount, 0);
});

test('las sesiones quedan guardadas en el historial del paciente', async () => {
  const patient = await (await api('/patients', { method: 'POST', body: { alias: 'Paciente C' } })).json();
  const vr = client('vr');
  await vr.next('hello');
  const console_ = client('console');
  await console_.next('hello');

  await console_.send('session.start', { patientId: 'no-existe' });
  assert.equal((await console_.next('error')).payload.code, 'unknown_patient');

  const seen = new Set();
  for (const value of [60, 35]) {
    await console_.send('session.start', { patientId: patient.id });
    const started = await console_.next('session.start', (message) => !seen.has(message.payload.id));
    seen.add(started.payload.id);
    assert.equal(started.payload.patientId, patient.id);
    assert.equal(started.payload.patientAlias, 'Paciente C');
    await vr.send('suds.response', { id: `suds-${value}`, value, level: 1, scene: 'acrophobia', answeredAt: Date.now() });
    await vr.next('suds.ack', (message) => message.payload.id === `suds-${value}`);
    await console_.send('session.end');
    await console_.next('session.end', (message) => message.payload.session.id === started.payload.id);
  }

  const history = await (await api(`/patients/${patient.id}`)).json();
  assert.equal(history.patient.alias, 'Paciente C');
  assert.deepEqual(history.sessions.map((session) => session.summary.sudsLast), [60, 35]);
  assert.ok(history.sessions.every((session) => session.endedAt));

  const listed = (await (await api('/patients')).json()).find((item) => item.id === patient.id);
  assert.equal(listed.sessionCount, 2);
  assert.equal(listed.maxLevel, 1);
  assert.equal((await api('/patients/no-existe')).status, 404);

  await vr.close();
  await console_.close();
});

test('una base de datos anterior al registro convierte cada alias en un paciente', () => {
  const file = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'acrofobia-')), 'legacy.db');
  const legacy = new DatabaseSync(file);
  legacy.exec('CREATE TABLE sessions (id TEXT PRIMARY KEY, patient_alias TEXT NOT NULL, started_at INTEGER NOT NULL, ended_at INTEGER)');
  const insert = legacy.prepare('INSERT INTO sessions VALUES (?, ?, ?, ?)');
  insert.run('s1', 'Ana', 1000, 2000);
  insert.run('s2', 'ana', 3000, 4000);
  insert.run('s3', 'Luis', 5000, null);
  legacy.close();

  const db = openDatabase(file);
  const patientRepository = new PatientRepository(db);
  const repository = new SessionRepository(db);
  const listed = patientRepository.list();
  assert.deepEqual(listed.map((patient) => [patient.alias, patient.sessionCount]).sort(), [['Ana', 2], ['Luis', 1]]);
  assert.equal(patientRepository.findByAlias('ANA').createdAt, 1000);
  assert.equal(repository.findSession('s3').patientId, patientRepository.findByAlias('Luis').id);
  db.close();

  // Opening it again changes nothing.
  const again = openDatabase(file);
  assert.equal(new PatientRepository(again).list().length, 2);
  again.close();
});

test('CRUD completo de pacientes: perfil clínico, aptitud, edición de alias y eliminación', async () => {
  const createdRes = await api('/patients', {
    method: 'POST',
    body: {
      alias: 'Paciente Clínico',
      conditions: ['motion_sickness', 'panic_history'],
      conditionsOther: 'Usa lentes graduados',
      eligibility: 'caution',
      eligibilityNotes: 'Limitar balanceo al 40 %.',
      ageRange: '26-40',
      vrExperience: 'none',
      baselineFear: 72,
      notes: 'Notas iniciales.',
    },
  });
  assert.equal(createdRes.status, 201);
  const created = await createdRes.json();
  assert.deepEqual(created.conditions, ['motion_sickness', 'panic_history']);
  assert.equal(created.eligibility, 'caution');
  assert.equal(created.baselineFear, 72);

  // Rechaza valores inválidos de aptitud o condición desconocida.
  assert.equal((await api('/patients', { method: 'POST', body: { alias: 'Mal', eligibility: 'invalido' } })).status, 400);
  assert.equal((await api('/patients', { method: 'POST', body: { alias: 'Mal2', conditions: ['desconocida'] } })).status, 400);

  // Edición parcial y cambio de alias.
  const patchedRes = await api(`/patients/${created.id}`, {
    method: 'PATCH',
    body: {
      alias: 'Paciente Editado',
      eligibility: 'apt',
      conditions: [],
    },
  });
  assert.equal(patchedRes.status, 200);
  const patched = await patchedRes.json();
  assert.equal(patched.alias, 'Paciente Editado');
  assert.equal(patched.eligibility, 'apt');
  assert.deepEqual(patched.conditions, []);
  assert.equal(patched.ageRange, '26-40');

  // Rechaza alias duplicado al editar.
  await api('/patients', { method: 'POST', body: { alias: 'Otro Paciente' } });
  assert.equal((await api(`/patients/${created.id}`, { method: 'PATCH', body: { alias: 'otro paciente' } })).status, 409);

  // No permite eliminar mientras tenga una sesión activa.
  const console_ = client('console');
  await console_.next('hello');
  await console_.send('session.start', { patientId: created.id });
  await console_.next('session.start');

  const blockedDelete = await api(`/patients/${created.id}`, { method: 'DELETE' });
  assert.equal(blockedDelete.status, 409);

  await console_.send('session.end');
  await console_.next('session.end');
  await console_.close();

  // Permite eliminar cuando la sesión ya terminó, limpiando sesiones asociadas.
  const deletedRes = await api(`/patients/${created.id}`, { method: 'DELETE' });
  assert.equal(deletedRes.status, 200);
  assert.equal((await api(`/patients/${created.id}`)).status, 404);
});

test('computeLinearRegression calcula tendencia, pendiente y R² correctamente', () => {
  assert.equal(computeLinearRegression([{ x: 0, y: 50 }]), null);
  assert.equal(computeLinearRegression([{ x: 1, y: 20 }, { x: 1, y: 40 }]), null);

  const down = computeLinearRegression([
    { x: 0, y: 80 },
    { x: 1, y: 60 },
    { x: 2, y: 40 },
    { x: 3, y: 20 },
  ]);
  assert.equal(down.trend, 'down');
  assert.equal(Math.round(down.slope), -20);
  assert.equal(Math.round(down.rSquared * 100), 100);

  const flat = computeLinearRegression([
    { x: 0, y: 50 },
    { x: 1, y: 50 },
    { x: 2, y: 50 },
  ]);
  assert.equal(flat.trend, 'flat');
  assert.equal(flat.slope, 0);
});

test('seedDemoData genera pacientes, sesiones y pendiente negativa de habituación', () => {
  const db = openDatabase(':memory:');
  const summary = seedDemoData(db);
  assert.equal(summary.length, 3);
  const hab = summary.find((item) => item.alias === 'Demo Habituación');
  assert.equal(hab.sessions, 6);
  assert.equal(hab.points, 216);

  const sessions = new SessionRepository(db);
  const patientSessions = sessions.listPatientSessions(hab.id);
  const firstSuds = sessions.listSudsResponses(patientSessions[0].id);
  const points = firstSuds.map((item) => ({ x: (item.answeredAt - patientSessions[0].startedAt) / 60000, y: item.value }));
  const reg = computeLinearRegression(points);
  assert.ok(reg && reg.slope < 0, 'la primera sesión demo debe mostrar pendiente negativa');
  db.close();
});
