#!/usr/bin/env node
// Script automatizado para poblar o simular terapia multi-punto y visualizar regresiones lineales.
// Modos:
//   --mode seed  Inserta pacientes y sesiones históricas con muchos puntos SUDS cada 5 s en SQLite.
//   --mode live  Conecta al servidor en vivo como consola+VR automatizados y envía puntos en tiempo real.

import { randomUUID } from 'node:crypto';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { config } from '../server/src/config.js';
import { openDatabase } from '../server/src/db/database.js';
import { PatientRepository } from '../server/src/db/patientRepository.js';
import { SessionRepository } from '../server/src/db/sessionRepository.js';

const LEVELS = [
  { number: 1, name: 'La orilla', stimuli: { height: 35, wind: 15, sway: 0, fog: 25, sound: 55 } },
  { number: 2, name: 'Primer tramo', stimuli: { height: 45, wind: 25, sway: 20, fog: 20, sound: 65 } },
  { number: 3, name: 'Centro', stimuli: { height: 75, wind: 40, sway: 40, fog: 12, sound: 75 } },
  { number: 4, name: 'Mirar abajo', stimuli: { height: 100, wind: 70, sway: 65, fog: 5, sound: 85 } },
];

const clamp = (value, min = 0, max = 100) => Math.min(max, Math.max(min, value));

function createRng(seed = 20261201) {
  let state = seed >>> 0;
  return () => {
    state = (1664525 * state + 1013904223) >>> 0;
    return state / 0x100000000;
  };
}

/**
 * Inserta 3 pacientes de prueba con distintos estados de aptitud y múltiples sesiones ricas en puntos
 * para comprobar inmediatamente las regresiones lineales intra-sesión e inter-sesión.
 */
export function seedDemoData(db, { force = false, now = Date.now() } = {}) {
  const patients = new PatientRepository(db);
  const sessions = new SessionRepository(db);
  const rand = createRng();

  const specs = [
    {
      alias: 'Demo Habituación',
      notes: 'Responde bien a exposición gradual cada 5 s; muestra habituación clara entre sesiones.',
      conditions: [],
      conditionsOther: '',
      eligibility: 'apt',
      eligibilityNotes: 'Apto sin restricciones.',
      ageRange: '26-40',
      vrExperience: 'basic',
      baselineFear: 78,
      sessionCount: 6,
      pointsPerSession: 36,
      startBase: 76,
      endBase: 28,
      sessionDrop: 6,
    },
    {
      alias: 'Demo Precaución',
      notes: 'Antecedente de cinetosis leve; iniciar niveles progresivamente vigilando balanceo.',
      conditions: ['motion_sickness', 'panic_history'],
      conditionsOther: 'Usa lentes graduados.',
      eligibility: 'caution',
      eligibilityNotes: 'Realizar pausas en prado si aparece mareo; balanceo moderado.',
      ageRange: '18-25',
      vrExperience: 'none',
      baselineFear: 82,
      sessionCount: 4,
      pointsPerSession: 24,
      startBase: 82,
      endBase: 46,
      sessionDrop: 5,
    },
    {
      alias: 'Demo No Apto',
      notes: 'Cribado positivo en factores de riesgo alto; no iniciar inmersión VR.',
      conditions: ['photosensitive_epilepsy', 'severe_vestibular'],
      conditionsOther: 'Derivado a intervención alternativa sin visor VR.',
      eligibility: 'not_apt',
      eligibilityNotes: 'Contraindicación absoluta para exposición VR.',
      ageRange: '41-60',
      vrExperience: 'none',
      baselineFear: 90,
      sessionCount: 0,
      pointsPerSession: 0,
    },
  ];

  const created = [];
  const DAY_MS = 24 * 60 * 60 * 1000;
  const STEP_MS = 5000;

  for (const spec of specs) {
    const existing = patients.findByAlias(spec.alias);
    if (existing) {
      if (!force) {
        created.push({ alias: spec.alias, id: existing.id, skipped: true, sessions: 0, points: 0 });
        continue;
      }
      patients.delete(existing.id);
    }

    const patient = patients.create(
      {
        alias: spec.alias,
        notes: spec.notes,
        conditions: spec.conditions,
        conditionsOther: spec.conditionsOther,
        eligibility: spec.eligibility,
        eligibilityNotes: spec.eligibilityNotes,
        ageRange: spec.ageRange,
        vrExperience: spec.vrExperience,
        baselineFear: spec.baselineFear,
      },
      now - 14 * DAY_MS,
    );

    let totalPoints = 0;
    for (let sIndex = 0; sIndex < spec.sessionCount; sIndex += 1) {
      const startedAt = now - (spec.sessionCount - sIndex) * 2 * DAY_MS;
      const session = sessions.createSession(patient, startedAt);
      sessions.addEvent({
        sessionId: session.id,
        ts: startedAt,
        source: 'server',
        type: 'session.start',
        payload: { patientId: patient.id, patientAlias: patient.alias },
      });

      const sessionStartSuds = spec.startBase - sIndex * spec.sessionDrop;
      const sessionEndSuds = spec.endBase - sIndex * (spec.sessionDrop * 0.7);
      let currentLevel = 0;

      for (let pIndex = 0; pIndex < spec.pointsPerSession; pIndex += 1) {
        const progress = pIndex / Math.max(1, spec.pointsPerSession - 1);
        const targetLevel = Math.min(4, Math.floor(progress * 4) + 1);
        const ts = startedAt + (pIndex + 1) * STEP_MS;

        if (targetLevel !== currentLevel) {
          currentLevel = targetLevel;
          const lvl = LEVELS[currentLevel - 1];
          sessions.addEvent({
            sessionId: session.id,
            ts: ts - 1500,
            source: 'console',
            type: 'level.set',
            payload: { level: currentLevel },
          });
          sessions.addEvent({
            sessionId: session.id,
            ts: ts - 1000,
            source: 'vr',
            type: 'state.update',
            payload: {
              scene: 'acrophobia',
              level: currentLevel,
              levelName: lvl.name,
              stimuli: lvl.stimuli,
              targets: lvl.stimuli,
              sudsIntervalSeconds: 5,
            },
          });
        }

        const lvl = LEVELS[currentLevel - 1];
        const linear = sessionStartSuds + (sessionEndSuds - sessionStartSuds) * progress;
        const levelBump = pIndex > 0 && pIndex % Math.ceil(spec.pointsPerSession / 4) === 0 ? 5 : 0;
        const noise = (rand() - 0.5) * 8;
        const value = Math.round(clamp(linear + levelBump + noise, 5, 98));

        sessions.addSudsResponse(
          session.id,
          {
            id: randomUUID(),
            value,
            level: currentLevel,
            scene: 'acrophobia',
            trigger: 'auto',
            answeredAt: ts,
            queued: false,
            stimuli: lvl.stimuli,
          },
          ts + 120,
        );
        totalPoints += 1;
      }

      const endedAt = startedAt + (spec.pointsPerSession + 2) * STEP_MS;
      sessions.addEvent({
        sessionId: session.id,
        ts: endedAt - 1000,
        source: 'console',
        type: 'calm.trigger',
        payload: { source: 'console' },
      });
      sessions.addEvent({
        sessionId: session.id,
        ts: endedAt,
        source: 'server',
        type: 'session.end',
        payload: { reason: 'console' },
      });
      sessions.endSession(session.id, endedAt);
    }

    created.push({
      alias: spec.alias,
      id: patient.id,
      skipped: false,
      sessions: spec.sessionCount,
      points: totalPoints,
    });
  }

  return created;
}

async function resolveWebSocket() {
  if (typeof globalThis.WebSocket === 'function') return globalThis.WebSocket;
  const wsPkg = await import('../server/node_modules/ws/index.js');
  return wsPkg.WebSocket ?? wsPkg.default;
}

function parseArgs(argv) {
  const opts = {
    mode: 'seed',
    url: process.env.SERVER_URL ?? 'ws://localhost:8080',
    alias: 'Demo En Vivo',
    points: 24,
    interval: 5,
    force: false,
    keepOpen: false,
    help: false,
  };

  for (let i = 0; i < argv.length; i += 1) {
    const arg = argv[i];
    if (arg === '--help' || arg === '-h') opts.help = true;
    else if (arg === '--force') opts.force = true;
    else if (arg === '--keep-open') opts.keepOpen = true;
    else if (arg === '--mode' && argv[i + 1]) opts.mode = argv[++i];
    else if (arg === '--url' && argv[i + 1]) opts.url = argv[++i];
    else if (arg === '--alias' && argv[i + 1]) opts.alias = argv[++i];
    else if (arg === '--points' && argv[i + 1]) opts.points = Math.max(2, Number(argv[++i]) || 24);
    else if (arg === '--interval' && argv[i + 1]) opts.interval = Math.max(1, Number(argv[++i]) || 5);
  }
  return opts;
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

async function runLiveDemo(opts) {
  const WS = await resolveWebSocket();
  const httpBase = opts.url.replace(/^ws(s?):\/\//, 'http$1://');

  console.log(`Conectando demo automatizada en vivo a ${opts.url} (${opts.points} puntos cada ${opts.interval} s)…`);

  const listRes = await fetch(`${httpBase}/api/patients`);
  if (!listRes.ok) throw new Error(`No se pudo consultar ${httpBase}/api/patients (${listRes.status})`);
  const existingList = await listRes.json();
  let patient = existingList.find((item) => item.alias.toLowerCase() === opts.alias.toLowerCase());
  if (!patient) {
    const createRes = await fetch(`${httpBase}/api/patients`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        alias: opts.alias,
        eligibility: 'apt',
        ageRange: '26-40',
        vrExperience: 'basic',
        baselineFear: 75,
        eligibilityNotes: 'Paciente generado automáticamente para demostración en vivo.',
        notes: 'Simulación multi-punto para regresión lineal.',
      }),
    });
    if (!createRes.ok) throw new Error(`No se pudo crear el paciente demo (${createRes.status})`);
    patient = await createRes.json();
  }

  const openSocket = (role, extra = {}) => new Promise((resolve, reject) => {
    const ws = new WS(opts.url);
    const send = (type, payload = {}) => ws.send(JSON.stringify({ type, payload, ts: Date.now() }));
    ws.addEventListener('open', () => {
      send('hello', { role, ...extra });
      resolve({ ws, send });
    });
    ws.addEventListener('error', (err) => reject(err.error ?? new Error(`Error WebSocket (${role})`)));
  });

  const consoleSock = await openSocket('console');
  const vrSock = await openSocket('vr', {
    client: 'auto-demo',
    version: '1.0',
    levels: LEVELS.map(({ number, name }) => ({ number, name, description: `Nivel ${number}` })),
  });

  await sleep(300);
  consoleSock.send('session.start', { patientId: patient.id });
  await sleep(300);
  consoleSock.send('suds.config', { intervalSeconds: Math.max(5, Math.round(opts.interval)) });

  const rand = createRng(Date.now());
  for (let i = 0; i < opts.points; i += 1) {
    const progress = i / Math.max(1, opts.points - 1);
    const levelNumber = Math.min(4, Math.floor(progress * 4) + 1);
    const level = LEVELS[levelNumber - 1];

    if (i === 0 || Math.floor(((i - 1) / Math.max(1, opts.points - 1)) * 4) + 1 !== levelNumber) {
      consoleSock.send('level.set', { level: levelNumber });
      vrSock.send('state.update', {
        scene: 'acrophobia',
        level: levelNumber,
        levelName: level.name,
        stimuli: level.stimuli,
        targets: level.stimuli,
        sudsIntervalSeconds: Math.max(5, Math.round(opts.interval)),
        transitioning: false,
        sudsOpen: false,
      });
    }

    const baseTrend = 78 - 46 * progress;
    const value = Math.round(clamp(baseTrend + (rand() - 0.5) * 10, 5, 98));
    vrSock.send('suds.response', {
      id: randomUUID(),
      value,
      level: levelNumber,
      scene: 'acrophobia',
      trigger: 'auto',
      answeredAt: Date.now(),
      stimuli: level.stimuli,
    });
    console.log(`  [${i + 1}/${opts.points}] Nivel ${levelNumber} · SUDS ${value}`);
    if (i < opts.points - 1) await sleep(opts.interval * 1000);
  }

  if (!opts.keepOpen) {
    await sleep(600);
    consoleSock.send('session.end');
    await sleep(400);
    console.log('Sesión en vivo finalizada y guardada en la base de datos.');
  } else {
    console.log('Sesión dejada abierta (--keep-open). Pulsa Ctrl+C cuando termines de revisarla.');
    await new Promise(() => {});
  }

  vrSock.ws.close();
  consoleSock.ws.close();
}

function printHelp() {
  console.log(`Uso: node tools/simulate-therapy.js [opciones]

Modos:
  --mode seed         Inserta pacientes y sesiones históricas en SQLite (por defecto)
  --mode live         Envía puntos SUDS en tiempo real al servidor WebSocket activo

Opciones:
  --force             (seed) Reemplaza los pacientes demo si ya existían
  --url <ws://...>    (live) URL del servidor (por defecto: ws://localhost:8080)
  --alias <texto>     (live) Alias del paciente (por defecto: "Demo En Vivo")
  --points <n>        (live) Cantidad de puntos SUDS a enviar (por defecto: 24)
  --interval <seg>    (live) Segundos entre puntos (por defecto: 5)
  --keep-open         (live) No finaliza la sesión automáticamente al terminar
`);
}

async function main() {
  const opts = parseArgs(process.argv.slice(2));
  if (opts.help) {
    printHelp();
    return;
  }

  if (opts.mode === 'seed') {
    const db = openDatabase(config.databaseFile);
    try {
      const summary = seedDemoData(db, { force: opts.force });
      console.log(`Base de datos lista: ${config.databaseFile}`);
      for (const item of summary) {
        if (item.skipped) {
          console.log(`  - ${item.alias}: ya existía (usa --force para regenerarlo).`);
        } else {
          console.log(`  - ${item.alias}: ${item.sessions} sesiones, ${item.points} puntos SUDS.`);
        }
      }
    } finally {
      db.close();
    }
    return;
  }

  if (opts.mode === 'live') {
    await runLiveDemo(opts);
    return;
  }

  throw new Error(`Modo desconocido: ${opts.mode}. Usa --mode seed o --mode live.`);
}

const isEntryPoint = process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (isEntryPoint || (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href)) {
  main().catch((error) => {
    console.error(`Error: ${error.message}`);
    process.exit(1);
  });
}
