// Consola del terapeuta: cliente WebSocket, controles, gráfica de SUDS y sugerencias.
import { SudsChart, LEVEL_COLORS } from './suds-chart.js';
import { ProgressChart } from './progress-chart.js';

const STIMULI = [
  { key: 'height', label: 'Altura' },
  { key: 'wind', label: 'Viento' },
  { key: 'sway', label: 'Balanceo' },
  { key: 'fog', label: 'Niebla' },
  { key: 'sound', label: 'Sonido' },
];

const DEFAULT_LEVELS = [
  { number: 1, name: 'La orilla' },
  { number: 2, name: 'Primer tramo' },
  { number: 3, name: 'Centro' },
  { number: 4, name: 'Mirar abajo' },
];

const SEND_INTERVAL_MS = 120;
const RECONNECT_MS = 2000;

const $ = (selector) => document.querySelector(selector);

const state = {
  socket: null,
  session: null,
  vrConnected: false,
  levels: DEFAULT_LEVELS,
  vrState: null,
  suds: [],
  chart: null,
  patients: [],
  patient: null,
  lastPatientId: null,
  progressChart: null,
};

// ---------- Conexión ----------

function connect() {
  const url = `${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}`;
  const socket = new WebSocket(url);
  state.socket = socket;
  setBadge('#server-status', 'warn', 'Servidor: conectando…');

  socket.addEventListener('open', () => {
    setBadge('#server-status', 'on', 'Servidor conectado');
    send('hello', { role: 'console' });
  });

  socket.addEventListener('message', (event) => {
    try {
      handle(JSON.parse(event.data));
    } catch (error) {
      console.error('Mensaje inválido', error);
    }
  });

  socket.addEventListener('close', () => {
    setBadge('#server-status', 'off', 'Servidor desconectado · reintentando');
    setVrStatus(false);
    setTimeout(connect, RECONNECT_MS);
  });
}

function send(type, payload = {}) {
  if (state.socket?.readyState !== WebSocket.OPEN) return false;
  state.socket.send(JSON.stringify({ type, payload, ts: Date.now() }));
  return true;
}

function handle({ type, payload, ts }) {
  switch (type) {
    case 'hello':
      setVrStatus(Boolean(payload.vr), payload.vr);
      if (payload.vrState) applyVrState(payload.vrState);
      if (payload.session) enterSession(payload.session, payload.suds ?? []);
      else if (!state.session) showView('start');
      break;
    case 'vr.status':
      setVrStatus(payload.connected, payload);
      log(payload.connected ? 'VR conectada' : 'VR desconectada', payload.connected ? 'info' : 'error');
      break;
    case 'session.start':
      enterSession(payload, []);
      log(`Sesión iniciada con «${payload.patientAlias}»`);
      break;
    case 'session.end':
      showSummary(payload);
      break;
    case 'state.update':
      applyVrState(payload);
      break;
    case 'suds.response':
      addSuds(payload);
      break;
    case 'calm.trigger':
      log('El paciente pulsó el botón de calma', 'calm', ts);
      break;
    case 'error':
      log(`Aviso: ${payload.message}`, 'error');
      // Outside a session the event log is not visible, so the warning is shown directly.
      if ($('#session-view').hidden) alert(payload.message);
      break;
    default:
      break;
  }
}

// ---------- Vistas ----------

function showView(name) {
  for (const view of ['start', 'patient', 'session', 'summary']) {
    $(`#${view}-view`).hidden = view !== name;
  }
  if (name === 'start') loadPatients();
}

function setBadge(selector, status, text) {
  const badge = $(selector);
  badge.dataset.state = status;
  badge.querySelector('.label').textContent = text;
}

function setVrStatus(connected, info) {
  state.vrConnected = connected;
  setBadge('#vr-status', connected ? 'on' : 'off', connected ? 'VR conectada' : 'VR desconectada');
  if (connected && info?.levels?.length) {
    state.levels = info.levels;
    renderLevels();
  }
}

// ---------- Pacientes ----------

function startSessionFor(patient) {
  if (!send('session.start', { patientId: patient.id })) alert('No hay conexión con el servidor.');
}

async function loadPatients() {
  try {
    state.patients = await requestJson('/api/patients');
  } catch (error) {
    state.patients = [];
    $('#patient-list').innerHTML = `<li class="muted">${escapeHtml(error.message)}</li>`;
    return;
  }
  renderPatients();
}

function renderPatients() {
  const list = $('#patient-list');
  const query = normalize($('#patient-search').value);
  const patients = state.patients.filter((patient) => normalize(patient.alias).includes(query));
  const total = state.patients.length;
  $('#patient-count').textContent = total === 1 ? '1 registrado' : `${total} registrados`;

  list.replaceChildren();
  if (!patients.length) {
    const empty = document.createElement('li');
    empty.className = 'muted';
    empty.textContent = total ? 'Ningún alias coincide con la búsqueda.' : 'Todavía no hay pacientes. Registra el primero con el formulario.';
    list.append(empty);
    return;
  }

  for (const patient of patients) {
    const item = document.createElement('li');
    const info = document.createElement('div');
    info.className = 'patient-info';
    const name = document.createElement('strong');
    name.textContent = patient.alias;
    const meta = document.createElement('span');
    meta.className = 'muted';
    meta.textContent = patientMeta(patient);
    info.append(name, meta);

    const actions = document.createElement('div');
    actions.className = 'patient-actions';
    const history = button('Historial', 'btn', () => openPatient(patient.id));
    history.setAttribute('aria-label', `Ver el historial de ${patient.alias}`);
    const start = button('Iniciar sesión', 'btn primary', () => startSessionFor(patient));
    start.setAttribute('aria-label', `Iniciar una sesión con ${patient.alias}`);
    actions.append(history, start);

    item.append(info, actions);
    list.append(item);
  }
}

function patientMeta(patient) {
  if (!patient.sessionCount) return `Sin sesiones · registrado el ${formatDate(patient.createdAt)}`;
  const sessions = patient.sessionCount === 1 ? '1 sesión' : `${patient.sessionCount} sesiones`;
  const level = patient.maxLevel ? ` · nivel máximo ${patient.maxLevel}` : '';
  return `${sessions} · última: ${formatDate(patient.lastSessionAt)}${level}`;
}

$('#patient-search').addEventListener('input', renderPatients);

$('#register-form').addEventListener('submit', async (event) => {
  event.preventDefault();
  const error = $('#register-error');
  const alias = $('#register-alias').value.trim();
  error.hidden = true;
  if (!alias) {
    showFormError('Escribe un alias para el paciente.');
    $('#register-alias').focus();
    return;
  }
  try {
    const patient = await requestJson('/api/patients', {
      method: 'POST',
      body: { alias, notes: $('#register-notes').value },
    });
    event.target.reset();
    openPatient(patient.id);
  } catch (failure) {
    showFormError(failure.message);
    $('#register-alias').focus();
  }
});

function showFormError(message) {
  const error = $('#register-error');
  error.textContent = message;
  error.hidden = false;
}

// ---------- Historial del paciente ----------

function setAliasEditing(editing) {
  $('#alias-display').hidden = editing;
  $('#alias-form').hidden = !editing;
  $('#alias-error').hidden = true;
  if (editing) {
    $('#alias-input').value = state.patient.alias;
    $('#alias-input').select();
    $('#alias-input').focus();
  }
}

$('#alias-edit').addEventListener('click', () => setAliasEditing(true));

$('#alias-cancel').addEventListener('click', () => {
  setAliasEditing(false);
  $('#alias-edit').focus();
});

$('#alias-form').addEventListener('keydown', (event) => {
  if (event.key === 'Escape') $('#alias-cancel').click();
});

$('#alias-form').addEventListener('submit', async (event) => {
  event.preventDefault();
  const error = $('#alias-error');
  const alias = $('#alias-input').value.trim();
  if (!alias) {
    error.textContent = 'El alias no puede quedar vacío.';
    error.hidden = false;
    return;
  }
  try {
    const patient = await requestJson(`/api/patients/${encodeURIComponent(state.patient.id)}`, {
      method: 'PATCH',
      body: { alias },
    });
    state.patient = patient;
    $('#patient-alias').textContent = patient.alias;
    $('#patient-start').setAttribute('aria-label', `Iniciar una sesión con ${patient.alias}`);
    setAliasEditing(false);
    $('#alias-edit').focus();
  } catch (failure) {
    error.textContent = failure.message;
    error.hidden = false;
    $('#alias-input').focus();
  }
});

async function openPatient(id) {
  let history;
  try {
    history = await requestJson(`/api/patients/${encodeURIComponent(id)}`);
  } catch (error) {
    alert(error.message);
    return;
  }
  state.patient = history.patient;
  showView('patient');
  window.scrollTo({ top: 0 });

  const { patient, sessions } = history;
  setAliasEditing(false);
  $('#patient-alias').textContent = patient.alias;
  $('#patient-created').textContent = formatDate(patient.createdAt);
  $('#patient-notes').value = patient.notes;
  $('#patient-notes-status').textContent = '';
  $('#patient-start').setAttribute('aria-label', `Iniciar una sesión con ${patient.alias}`);

  const finished = sessions.filter((session) => session.endedAt);
  const totalMs = finished.reduce((sum, session) => sum + session.summary.durationMs, 0);
  const levels = sessions.map((session) => session.summary.maxLevel).filter((level) => level != null);
  const lastWithSuds = [...sessions].reverse().find((session) => session.summary.sudsCount);
  const stats = [
    ['Sesiones', sessions.length],
    ['Tiempo total', sessions.length ? formatLongDuration(totalMs) : '—'],
    ['Nivel máximo', levels.length ? levelName(Math.max(...levels)) : '—'],
    ['SUDS promedio (última sesión)', lastWithSuds?.summary.sudsAverage ?? '—'],
  ];
  $('#patient-stats').innerHTML = stats
    .map(([label, value]) => `<div><dt>${label}</dt><dd>${escapeHtml(String(value))}</dd></div>`)
    .join('');

  renderHistoryTable(sessions);
  renderProgress(sessions);
}

function renderHistoryTable(sessions) {
  const body = $('#history-table tbody');
  body.replaceChildren();
  $('#history-table').hidden = !sessions.length;
  $('#history-empty').hidden = sessions.length > 0;

  // Newest first in the table; the number keeps the chronological order.
  sessions.forEach((session, index) => {
    const { summary } = session;
    const row = document.createElement('tr');
    const cells = [
      index + 1,
      formatDate(session.startedAt, true),
      session.endedAt ? formatDuration(summary.durationMs) : 'En curso',
      summary.maxLevel == null ? '—' : levelName(summary.maxLevel),
      summary.sudsCount,
      summary.sudsAverage ?? '—',
      summary.sudsPeak ?? '—',
      summary.sudsCount ? `${summary.sudsFirst} → ${summary.sudsLast}` : '—',
    ];
    for (const value of cells) {
      const cell = document.createElement('td');
      cell.textContent = String(value);
      row.append(cell);
    }
    const exportCell = document.createElement('td');
    const link = document.createElement('a');
    link.href = `/api/sessions/${session.id}/export.csv`;
    link.textContent = 'CSV';
    link.setAttribute('aria-label', `Exportar CSV de la sesión ${index + 1}`);
    exportCell.append(link);
    row.append(exportCell);
    body.prepend(row);
  });
}

function renderProgress(sessions) {
  const points = sessions
    .map((session, index) => ({
      label: `S${index + 1}`,
      title: `Sesión ${index + 1} · ${formatDate(session.startedAt, true)}`,
      summary: session.summary,
    }))
    .filter((point) => point.summary.sudsCount > 0);

  $('#progress-box').hidden = !points.length;
  $('#progress-empty').hidden = points.length > 0;
  if (!points.length) return;
  state.progressChart ??= new ProgressChart($('#progress-chart'));
  state.progressChart.update(points);
}

$('#back-to-patients').addEventListener('click', () => showView('start'));
$('#patient-start').addEventListener('click', () => state.patient && startSessionFor(state.patient));

$('#patient-notes-save').addEventListener('click', async () => {
  const status = $('#patient-notes-status');
  try {
    const patient = await requestJson(`/api/patients/${encodeURIComponent(state.patient.id)}`, {
      method: 'PATCH',
      body: { notes: $('#patient-notes').value },
    });
    state.patient = patient;
    $('#patient-notes').value = patient.notes;
    status.textContent = 'Notas guardadas.';
  } catch (error) {
    status.textContent = error.message;
  }
});

// ---------- Sesión ----------

let clockTimer = null;

function enterSession(session, suds) {
  const isNew = state.session?.id !== session.id;
  state.session = session;
  showView('session');
  $('#session-alias').textContent = session.patientAlias;
  $('#session-start').textContent = new Date(session.startedAt).toLocaleTimeString('es-EC', { timeStyle: 'short' });

  if (isNew) {
    state.suds = [];
    state.chart?.destroy();
    state.chart = new SudsChart($('#suds-chart'), session.startedAt);
    $('#event-log').replaceChildren();
    for (const response of suds) addSuds(response, true);
    if (state.vrState) state.chart.trackState(state.vrState);
  }

  clearInterval(clockTimer);
  clockTimer = setInterval(() => {
    $('#session-clock').textContent = formatDuration(Date.now() - session.startedAt);
    state.chart?.tick();
  }, 1000);
}

function renderLevels() {
  const container = $('#level-buttons');
  container.replaceChildren();
  for (const level of state.levels) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'btn';
    button.dataset.level = level.number;
    button.innerHTML = `<span>${level.number} · ${escapeHtml(level.name)}</span>`;
    if (level.description) {
      const small = document.createElement('small');
      small.textContent = level.description;
      button.append(small);
    }
    button.addEventListener('click', () => {
      send('level.set', { level: level.number });
      log(`Nivel ${level.number} solicitado`);
    });
    container.append(button);
  }
  highlightLevel(state.vrState?.level ?? 0);
  renderLegend();
}

function renderLegend() {
  const legend = $('#level-legend');
  legend.replaceChildren();
  const entries = [{ number: 0, name: 'Prado (descanso)' }, ...state.levels];
  for (const level of entries) {
    const span = document.createElement('span');
    span.innerHTML = `<i style="background:${LEVEL_COLORS[level.number] ?? LEVEL_COLORS[4]}"></i>${level.number ? `Nivel ${level.number}` : escapeHtml(level.name)}`;
    legend.append(span);
  }
}

function highlightLevel(level) {
  for (const button of document.querySelectorAll('#level-buttons .btn')) {
    button.setAttribute('aria-pressed', String(Number(button.dataset.level) === level));
  }
}

function renderStimuli() {
  const container = $('#stimuli');
  for (const { key, label } of STIMULI) {
    const row = document.createElement('div');
    row.className = 'stimulus';
    row.innerHTML = `
      <label for="stim-${key}">${label}</label>
      <input type="range" id="stim-${key}" min="0" max="100" step="1" value="0" aria-describedby="current-${key}">
      <output for="stim-${key}" id="out-${key}">0</output>
      <span class="current" id="current-${key}">En la VR: —</span>`;
    container.append(row);

    const input = row.querySelector('input');
    const output = row.querySelector('output');
    const throttled = throttle((value) => send('stimulus.set', { stimulus: key, value }), SEND_INTERVAL_MS);
    input.addEventListener('input', () => {
      input.dataset.editing = '1';
      output.textContent = input.value;
      throttled(Number(input.value));
    });
    input.addEventListener('change', () => {
      delete input.dataset.editing;
      log(`${label}: ${input.value}`);
    });
  }
}

function applyVrState(vrState) {
  state.vrState = vrState;
  const scene = vrState.scene === 'acrophobia' ? `Cañón · Nivel ${vrState.level}` : 'Prado (descanso)';
  $('#current-scene').textContent = vrState.transitioning ? `${scene} (en transición)` : scene;
  highlightLevel(vrState.level ?? 0);

  for (const { key } of STIMULI) {
    const input = $(`#stim-${key}`);
    const target = Math.round(vrState.targets?.[key] ?? 0);
    const current = Math.round(vrState.stimuli?.[key] ?? 0);
    if (!input.dataset.editing && document.activeElement !== input) {
      input.value = target;
      $(`#out-${key}`).textContent = target;
    }
    $(`#current-${key}`).textContent = `En la VR: ${current}`;
  }

  if (vrState.sudsIntervalSeconds) {
    const select = $('#suds-interval');
    const value = String(Math.round(vrState.sudsIntervalSeconds));
    if (![...select.options].some((option) => option.value === value)) {
      select.add(new Option(`${value} segundos`, value));
    }
    if (document.activeElement !== select) select.value = value;
  }

  state.chart?.trackState(vrState);
}

function addSuds(response, silent = false) {
  if (state.suds.some((item) => item.id === response.id)) return;
  state.suds.push(response);
  state.suds.sort((a, b) => a.answeredAt - b.answeredAt);
  state.chart?.addSuds(response);
  $('#last-suds').textContent = `${response.value} (nivel ${response.level})`;
  if (!silent) {
    const late = response.queued ? ' · enviado al reconectar' : '';
    log(`SUDS ${response.value} en nivel ${response.level}${late}`, 'suds', response.answeredAt);
  }
  updateSuggestion();
}

/** Simple heuristics. They only suggest; the therapist decides. */
function updateSuggestion() {
  const box = $('#suggestion');
  const recent = state.suds.filter((item) => item.level > 0).slice(-2);
  const last = state.suds.at(-1);
  let text = '';

  if (last && last.value >= 70) {
    text = 'Considerar bajar la intensidad.';
  } else if (recent.length === 2 && recent.every((item) => item.value <= 30)
      && Math.abs(recent[0].value - recent[1].value) <= 10 && recent[0].level === recent[1].level) {
    text = recent[1].level < state.levels.length ? 'Considerar subir de nivel.' : 'Ansiedad baja y estable en el último nivel.';
  }

  box.hidden = !text;
  $('#suggestion-text').textContent = text;
}

$('#calm-button').addEventListener('click', () => {
  send('calm.trigger');
  log('Botón de calma activado desde la consola', 'calm');
});

$('#suds-request').addEventListener('click', () => {
  send('suds.request');
  log('Pregunta SUDS solicitada');
});

$('#suds-interval-apply').addEventListener('click', () => {
  const seconds = Number($('#suds-interval').value);
  send('suds.config', { intervalSeconds: seconds });
  log(`Intervalo de SUDS: cada ${seconds} s`);
});

$('#end-button').addEventListener('click', () => {
  if (confirm('¿Terminar la sesión? Se guardará el resumen.')) send('session.end');
});

$('#new-session').addEventListener('click', () => {
  state.session = null;
  showView('start');
  $('#patient-search').focus();
});

$('#summary-history').addEventListener('click', () => {
  if (state.lastPatientId) openPatient(state.lastPatientId);
});

// ---------- Resumen ----------

function showSummary({ session, summary }) {
  clearInterval(clockTimer);
  state.session = null;
  state.lastPatientId = session.patientId;
  $('#summary-history').hidden = !session.patientId;
  showView('summary');

  const stats = [
    ['Paciente', session.patientAlias],
    ['Duración', formatDuration(summary.durationMs)],
    ['Respuestas SUDS', summary.sudsCount],
    ['Promedio', summary.sudsAverage ?? '—'],
    ['Pico', summary.sudsPeak ?? '—'],
    ['Primera → última', summary.sudsCount ? `${summary.sudsFirst} → ${summary.sudsLast}` : '—'],
    ['Nivel máximo', summary.maxLevel ?? '—'],
  ];
  $('#summary-stats').innerHTML = stats
    .map(([label, value]) => `<div><dt>${label}</dt><dd>${escapeHtml(String(value))}</dd></div>`)
    .join('');

  const rows = Object.entries(summary.byLevel)
    .map(([level, data]) => `<tr><td>${level === '0' ? 'Prado' : `Nivel ${level}`}</td><td>${data.count}</td><td>${data.first}</td><td>${data.last}</td><td>${data.peak}</td></tr>`)
    .join('');
  $('#summary-levels').innerHTML = rows
    ? `<h3>Por nivel</h3><table><thead><tr><th>Nivel</th><th>Respuestas</th><th>Primera</th><th>Última</th><th>Pico</th></tr></thead><tbody>${rows}</tbody></table>`
    : '';

  $('#export-link').href = `/api/sessions/${session.id}/export.csv`;
}

// ---------- Utilidades ----------

function log(message, kind = 'info', ts = Date.now()) {
  const item = document.createElement('li');
  item.dataset.kind = kind;
  const time = document.createElement('time');
  time.dateTime = new Date(ts).toISOString();
  time.textContent = new Date(ts).toLocaleTimeString('es-EC', { hour12: false });
  const text = document.createElement('span');
  text.textContent = message;
  item.append(time, text);
  $('#event-log').prepend(item);
}

function throttle(fn, ms) {
  let last = 0;
  let timer = null;
  let pending;
  return (value) => {
    pending = value;
    const wait = ms - (Date.now() - last);
    if (wait <= 0) {
      last = Date.now();
      fn(pending);
    } else if (!timer) {
      timer = setTimeout(() => {
        timer = null;
        last = Date.now();
        fn(pending);
      }, wait);
    }
  };
}

function formatDuration(ms) {
  const total = Math.max(0, Math.floor(ms / 1000));
  const minutes = String(Math.floor(total / 60)).padStart(2, '0');
  const seconds = String(total % 60).padStart(2, '0');
  return `${minutes}:${seconds}`;
}

/** fetch + JSON; rejects with the server's own message so it can be shown as is. */
async function requestJson(url, { method = 'GET', body } = {}) {
  let response;
  try {
    response = await fetch(url, {
      method,
      headers: body ? { 'Content-Type': 'application/json' } : undefined,
      body: body ? JSON.stringify(body) : undefined,
    });
  } catch {
    throw new Error('No hay conexión con el servidor.');
  }
  const data = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(data.error ?? `Error del servidor (${response.status}).`);
  return data;
}

function button(text, className, onClick) {
  const element = document.createElement('button');
  element.type = 'button';
  element.className = className;
  element.textContent = text;
  element.addEventListener('click', onClick);
  return element;
}

/** Lowercase and without accents, so "Andrés" matches "andres". */
function normalize(text) {
  return text.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLowerCase().trim();
}

function formatDate(ts, withTime = false) {
  return new Date(ts).toLocaleString('es-EC', withTime ? { dateStyle: 'medium', timeStyle: 'short' } : { dateStyle: 'medium' });
}

const levelName = (level) => (level === 0 ? 'Prado' : String(level));

function formatLongDuration(ms) {
  const minutes = Math.round(ms / 60000);
  if (ms > 0 && minutes < 1) return 'menos de 1 min';
  if (minutes < 60) return `${minutes} min`;
  return `${Math.floor(minutes / 60)} h ${String(minutes % 60).padStart(2, '0')} min`;
}

function escapeHtml(text) {
  return text.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);
}

renderStimuli();
renderLevels();
connect();
