// Consola del terapeuta: cliente WebSocket, gestión clínica de pacientes, controles, gráfica SUDS y regresión lineal.
import { SudsChart, LEVEL_COLORS } from './suds-chart.js';
import { ProgressChart } from './progress-chart.js';
import { describeRegression } from './regression.js';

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

const CLINICAL_CONDITIONS = [
  { key: 'photosensitive_epilepsy', label: 'Epilepsia fotosensible o convulsiones', risk: 'high' },
  { key: 'severe_cardiovascular', label: 'Afección cardiovascular grave o arritmia no controlada', risk: 'high' },
  { key: 'severe_vestibular', label: 'Trastorno vestibular grave o vértigo incapacitante', risk: 'high' },
  { key: 'acute_psychiatric', label: 'Episodio psicótico agudo o disociación severa', risk: 'high' },
  { key: 'motion_sickness', label: 'Mareo por movimiento / cinetosis frecuente', risk: 'moderate' },
  { key: 'migraine_visual', label: 'Migraña frecuente o sensibilidad visual intensa', risk: 'moderate' },
  { key: 'pregnancy', label: 'Embarazo', risk: 'moderate' },
  { key: 'panic_history', label: 'Antecedentes de crisis de pánico severas', risk: 'moderate' },
  { key: 'respiratory_asthma', label: 'Asma o hiperventilación ante estrés agudo', risk: 'moderate' },
];

const CONDITION_BY_KEY = new Map(CLINICAL_CONDITIONS.map((item) => [item.key, item]));

const ELIGIBILITY_META = {
  apt: { icon: '✓', label: 'Apto' },
  caution: { icon: '⚠', label: 'Apto con precaución' },
  not_apt: { icon: '✕', label: 'No apto' },
  pending: { icon: '○', label: 'Sin evaluar' },
};

const VR_EXPERIENCE_LABELS = {
  '': 'No especificada',
  none: 'Ninguna',
  basic: 'Básica / ocasional',
  frequent: 'Frecuente',
};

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
  modalChart: null,
  patients: [],
  patient: null,
  lastPatientId: null,
  progressChart: null,
  eligibilityFilter: 'all',
  editingPatientId: null,
  eligibilityTouched: false,
};

let toastTimer = null;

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

function showToast(message) {
  const toast = $('#toast');
  toast.textContent = message;
  toast.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { toast.hidden = true; }, 3200);
}

// ---------- Pacientes (CRUD y cribado clínico) ----------

function startSessionFor(patient) {
  if (patient.eligibility === 'not_apt') {
    const proceed = confirm(
      `«${patient.alias}» está marcado como NO APTO para terapia VR.\n¿Seguro que deseas iniciar una sesión de todas formas?`,
    );
    if (!proceed) return;
  }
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

function updateFilterCounts() {
  const counts = { all: state.patients.length, apt: 0, caution: 0, not_apt: 0, pending: 0 };
  for (const patient of state.patients) {
    const key = ELIGIBILITY_META[patient.eligibility] ? patient.eligibility : 'pending';
    counts[key] += 1;
  }
  for (const [key, count] of Object.entries(counts)) {
    const el = document.querySelector(`[data-count-for="${key}"]`);
    if (el) el.textContent = String(count);
  }
}

function renderPatients() {
  updateFilterCounts();
  const list = $('#patient-list');
  const query = normalize($('#patient-search').value);
  const filter = state.eligibilityFilter;

  const patients = state.patients.filter((patient) => {
    const eligibility = ELIGIBILITY_META[patient.eligibility] ? patient.eligibility : 'pending';
    if (filter !== 'all' && eligibility !== filter) return false;
    if (!query) return true;
    const conditionLabels = (patient.conditions ?? [])
      .map((key) => CONDITION_BY_KEY.get(key)?.label ?? key)
      .join(' ');
    const haystack = normalize(
      `${patient.alias} ${patient.notes} ${patient.conditionsOther ?? ''} ${patient.eligibilityNotes ?? ''} ${conditionLabels}`,
    );
    return haystack.includes(query);
  });

  const total = state.patients.length;
  $('#patient-count').textContent = total === 1 ? '1 registrado' : `${total} registrados`;

  list.replaceChildren();
  if (!patients.length) {
    const empty = document.createElement('li');
    empty.className = 'muted';
    empty.textContent = total
      ? 'Ningún paciente coincide con el filtro o la búsqueda.'
      : 'Todavía no hay pacientes. Pulsa «+ Nuevo paciente» para registrar el primero.';
    list.append(empty);
    return;
  }

  for (const patient of patients) {
    const item = document.createElement('li');
    const info = document.createElement('div');
    info.className = 'patient-info';

    const nameRow = document.createElement('div');
    nameRow.className = 'patient-name-row';
    const name = document.createElement('strong');
    name.textContent = patient.alias;
    nameRow.append(name, createEligibilityBadge(patient.eligibility));

    const meta = document.createElement('span');
    meta.className = 'muted';
    meta.textContent = patientMeta(patient);
    info.append(nameRow, meta);

    const tags = createConditionChips(patient, 3);
    if (tags) info.append(tags);

    const actions = document.createElement('div');
    actions.className = 'patient-actions';

    const historyBtn = button('Ver ficha', 'btn', () => openPatient(patient.id));
    historyBtn.setAttribute('aria-label', `Ver ficha e historial de ${patient.alias}`);

    const editBtn = button('Editar', 'btn', () => openPatientModal(patient));
    editBtn.setAttribute('aria-label', `Editar ficha de ${patient.alias}`);

    const startBtn = button('Iniciar sesión', 'btn primary', () => startSessionFor(patient));
    startBtn.setAttribute('aria-label', `Iniciar una sesión con ${patient.alias}`);

    const deleteBtn = button('Eliminar', 'btn danger', () => deletePatient(patient));
    deleteBtn.setAttribute('aria-label', `Eliminar a ${patient.alias}`);

    actions.append(historyBtn, editBtn, startBtn, deleteBtn);
    item.append(info, actions);
    list.append(item);
  }
}

function createEligibilityBadge(eligibility) {
  const key = ELIGIBILITY_META[eligibility] ? eligibility : 'pending';
  const meta = ELIGIBILITY_META[key];
  const badge = document.createElement('span');
  badge.className = 'eligibility-badge';
  badge.dataset.eligibility = key;
  badge.textContent = `${meta.icon} ${meta.label}`;
  return badge;
}

function createConditionChips(patient, limit = Infinity) {
  const keys = patient.conditions ?? [];
  const hasOther = Boolean(patient.conditionsOther?.trim());
  if (!keys.length && !hasOther) return null;

  const container = document.createElement('div');
  container.className = 'patient-tags';

  keys.slice(0, limit).forEach((key) => {
    const def = CONDITION_BY_KEY.get(key);
    const chip = document.createElement('span');
    chip.className = `chip ${def?.risk ?? 'moderate'}`;
    chip.textContent = def?.label ?? key;
    container.append(chip);
  });

  if (keys.length > limit) {
    const more = document.createElement('span');
    more.className = 'chip';
    more.textContent = `+${keys.length - limit} más`;
    container.append(more);
  } else if (hasOther) {
    const other = document.createElement('span');
    other.className = 'chip';
    other.textContent = patient.conditionsOther.trim();
    container.append(other);
  }
  return container;
}

function patientMeta(patient) {
  const profileParts = [];
  if (patient.ageRange) profileParts.push(`${patient.ageRange} años`);
  if (patient.baselineFear != null) profileParts.push(`Miedo base: ${patient.baselineFear}/100`);

  let sessionText;
  if (!patient.sessionCount) {
    sessionText = `Sin sesiones · registrado el ${formatDate(patient.createdAt)}`;
  } else {
    const sessions = patient.sessionCount === 1 ? '1 sesión' : `${patient.sessionCount} sesiones`;
    const level = patient.maxLevel ? ` · nivel máx. ${patient.maxLevel}` : '';
    sessionText = `${sessions} · última: ${formatDate(patient.lastSessionAt)}${level}`;
  }
  return profileParts.length ? `${profileParts.join(' · ')} · ${sessionText}` : sessionText;
}

$('#patient-search').addEventListener('input', renderPatients);

$('#eligibility-filters').addEventListener('click', (event) => {
  const btn = event.target.closest('[data-filter]');
  if (!btn) return;
  state.eligibilityFilter = btn.dataset.filter;
  for (const pill of document.querySelectorAll('#eligibility-filters .pill-btn')) {
    pill.setAttribute('aria-pressed', String(pill === btn));
  }
  renderPatients();
});

// ---------- Modal Crear / Editar Paciente ----------

function renderConditionCheckboxes() {
  const highBox = $('#conditions-high');
  const modBox = $('#conditions-moderate');
  highBox.replaceChildren();
  modBox.replaceChildren();

  for (const cond of CLINICAL_CONDITIONS) {
    const label = document.createElement('label');
    label.className = 'condition-item';
    const input = document.createElement('input');
    input.type = 'checkbox';
    input.name = 'conditions';
    input.value = cond.key;
    input.addEventListener('change', onScreeningChange);
    const span = document.createElement('span');
    span.textContent = cond.label;
    label.append(input, span);
    (cond.risk === 'high' ? highBox : modBox).append(label);
  }
}

function computeSuggestedEligibility(selectedKeys, otherText) {
  const highSelected = selectedKeys.filter((key) => CONDITION_BY_KEY.get(key)?.risk === 'high');
  const modSelected = selectedKeys.filter((key) => CONDITION_BY_KEY.get(key)?.risk === 'moderate');

  if (highSelected.length) {
    return {
      value: 'not_apt',
      title: 'Sugerencia según cribado: No apto',
      reason: `Presenta ${highSelected.length} contraindicación(es) principal(es) de riesgo alto para VR.`,
    };
  }
  if (modSelected.length || otherText.trim()) {
    return {
      value: 'caution',
      title: 'Sugerencia según cribado: Apto con precaución',
      reason: 'Hay condiciones a vigilar; se recomienda empezar en niveles bajos y monitorear síntomas.',
    };
  }
  return {
    value: 'apt',
    title: 'Sugerencia según cribado: Apto',
    reason: 'No se marcaron contraindicaciones ni factores de riesgo.',
  };
}

function selectedFormConditions() {
  return [...document.querySelectorAll('#patient-form input[name="conditions"]:checked')].map((el) => el.value);
}

function setFormEligibility(value) {
  const radio = document.querySelector(`#pf-eligibility-group input[name="eligibility"][value="${value}"]`);
  if (radio) radio.checked = true;
}

function updateEligibilitySuggestion({ autoApply = false } = {}) {
  const suggestion = computeSuggestedEligibility(selectedFormConditions(), $('#pf-conditions-other').value);
  const banner = $('#eligibility-suggestion-banner');
  banner.dataset.level = suggestion.value;
  $('#eligibility-suggestion-title').textContent = suggestion.title;
  $('#eligibility-suggestion-reason').textContent = suggestion.reason;
  banner.dataset.suggested = suggestion.value;
  if (autoApply) setFormEligibility(suggestion.value);
}

function onScreeningChange() {
  updateEligibilitySuggestion({ autoApply: !state.eligibilityTouched });
}

function openPatientModal(patient = null) {
  state.editingPatientId = patient?.id ?? null;
  state.eligibilityTouched = Boolean(patient);
  $('#pf-error').hidden = true;

  $('#patient-modal-kicker').textContent = patient ? 'Editar ficha clínica' : 'Registro clínico anónimo';
  $('#patient-modal-title').textContent = patient ? `Editar a «${patient.alias}»` : 'Nuevo paciente';
  $('#patient-modal-submit').textContent = patient ? 'Guardar cambios' : 'Registrar paciente';

  $('#pf-alias').value = patient?.alias ?? '';
  $('#pf-age-range').value = patient?.ageRange ?? '';
  $('#pf-vr-experience').value = patient?.vrExperience ?? '';
  $('#pf-baseline-fear').value = patient?.baselineFear ?? '';
  $('#pf-conditions-other').value = patient?.conditionsOther ?? '';
  $('#pf-eligibility-notes').value = patient?.eligibilityNotes ?? '';
  $('#pf-notes').value = patient?.notes ?? '';

  const selected = new Set(patient?.conditions ?? []);
  for (const checkbox of document.querySelectorAll('#patient-form input[name="conditions"]')) {
    checkbox.checked = selected.has(checkbox.value);
  }

  if (patient) {
    setFormEligibility(patient.eligibility ?? 'pending');
    updateEligibilitySuggestion({ autoApply: false });
  } else {
    updateEligibilitySuggestion({ autoApply: true });
  }

  $('#patient-modal').showModal();
  $('#pf-alias').focus();
}

function closePatientModal() {
  $('#patient-modal').close();
}

$('#open-register-modal').addEventListener('click', () => openPatientModal(null));
$('#patient-modal-close').addEventListener('click', closePatientModal);
$('#patient-modal-cancel').addEventListener('click', closePatientModal);
$('#pf-conditions-other').addEventListener('input', onScreeningChange);
$('#pf-eligibility-group').addEventListener('change', () => { state.eligibilityTouched = true; });
$('#apply-suggested-eligibility').addEventListener('click', () => {
  const suggested = $('#eligibility-suggestion-banner').dataset.suggested;
  if (suggested) {
    setFormEligibility(suggested);
    state.eligibilityTouched = true;
  }
});

$('#patient-form').addEventListener('submit', async (event) => {
  event.preventDefault();
  const errorBox = $('#pf-error');
  errorBox.hidden = true;

  const alias = $('#pf-alias').value.trim();
  if (!alias) {
    errorBox.textContent = 'Escribe un alias para el paciente.';
    errorBox.hidden = false;
    $('#pf-alias').focus();
    return;
  }

  const fearRaw = $('#pf-baseline-fear').value.trim();
  const payload = {
    alias,
    ageRange: $('#pf-age-range').value,
    vrExperience: $('#pf-vr-experience').value,
    baselineFear: fearRaw === '' ? null : Number(fearRaw),
    conditions: selectedFormConditions(),
    conditionsOther: $('#pf-conditions-other').value,
    eligibility: document.querySelector('#pf-eligibility-group input[name="eligibility"]:checked')?.value ?? 'pending',
    eligibilityNotes: $('#pf-eligibility-notes').value,
    notes: $('#pf-notes').value,
  };

  const isEdit = Boolean(state.editingPatientId);
  const url = isEdit ? `/api/patients/${encodeURIComponent(state.editingPatientId)}` : '/api/patients';
  const method = isEdit ? 'PATCH' : 'POST';

  try {
    const saved = await requestJson(url, { method, body: payload });
    closePatientModal();
    showToast(isEdit ? `Ficha de «${saved.alias}» actualizada.` : `Paciente «${saved.alias}» registrado.`);
    if (!$('#patient-view').hidden && state.patient?.id === saved.id) {
      await openPatient(saved.id);
    } else if (!isEdit) {
      await openPatient(saved.id);
    } else {
      await loadPatients();
    }
  } catch (failure) {
    errorBox.textContent = failure.message;
    errorBox.hidden = false;
    $('#pf-alias').focus();
  }
});

async function deletePatient(patient) {
  const countText = patient.sessionCount
    ? ` Se borrarán también sus ${patient.sessionCount} sesión(es) y respuestas SUDS.`
    : '';
  if (!confirm(`¿Eliminar al paciente «${patient.alias}»?${countText}\nEsta acción no se puede deshacer.`)) return;

  try {
    await requestJson(`/api/patients/${encodeURIComponent(patient.id)}`, { method: 'DELETE' });
    showToast(`Paciente «${patient.alias}» eliminado.`);
    if (state.patient?.id === patient.id) state.patient = null;
    if (state.lastPatientId === patient.id) state.lastPatientId = null;
    showView('start');
  } catch (error) {
    alert(error.message);
  }
}

// ---------- Ficha e historial del paciente ----------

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
  $('#patient-alias').textContent = patient.alias;

  const badge = $('#patient-eligibility-badge');
  const eligibilityKey = ELIGIBILITY_META[patient.eligibility] ? patient.eligibility : 'pending';
  const meta = ELIGIBILITY_META[eligibilityKey];
  badge.dataset.eligibility = eligibilityKey;
  badge.textContent = `${meta.icon} ${meta.label}`;

  const metaParts = [`Registrado el ${formatDate(patient.createdAt)}`];
  if (patient.ageRange) metaParts.push(`Edad: ${patient.ageRange} años`);
  if (patient.vrExperience) metaParts.push(`VR: ${VR_EXPERIENCE_LABELS[patient.vrExperience]}`);
  if (patient.baselineFear != null) metaParts.push(`Miedo base: ${patient.baselineFear}/100`);
  $('#patient-profile-meta').textContent = metaParts.join(' · ');

  $('#patient-notes').value = patient.notes;
  $('#patient-notes-status').textContent = '';
  $('#patient-start').setAttribute('aria-label', `Iniciar una sesión con ${patient.alias}`);

  renderPatientScreening(patient);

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

function renderPatientScreening(patient) {
  const container = $('#patient-screening-body');
  container.replaceChildren();

  const statusLine = document.createElement('div');
  const title = document.createElement('p');
  title.className = 'screening-block-title';
  title.textContent = 'Estado para terapia VR';
  statusLine.append(title, createEligibilityBadge(patient.eligibility));
  container.append(statusLine);

  const condBlock = document.createElement('div');
  const condTitle = document.createElement('p');
  condTitle.className = 'screening-block-title';
  condTitle.textContent = 'Enfermedades y factores registrados';
  condBlock.append(condTitle);

  const chips = createConditionChips(patient);
  if (chips) {
    condBlock.append(chips);
  } else {
    const none = document.createElement('p');
    none.className = 'muted';
    none.textContent = 'Sin contraindicaciones ni factores registrados.';
    condBlock.append(none);
  }
  container.append(condBlock);

  if (patient.conditionsOther?.trim() && (patient.conditions?.length ?? 0) > 0) {
    const otherBlock = document.createElement('div');
    const otherTitle = document.createElement('p');
    otherTitle.className = 'screening-block-title';
    otherTitle.textContent = 'Otras características';
    const otherText = document.createElement('p');
    otherText.textContent = patient.conditionsOther;
    otherBlock.append(otherTitle, otherText);
    container.append(otherBlock);
  }

  if (patient.eligibilityNotes?.trim()) {
    const obsBlock = document.createElement('div');
    const obsTitle = document.createElement('p');
    obsTitle.className = 'screening-block-title';
    obsTitle.textContent = 'Observaciones de aptitud';
    const obsText = document.createElement('p');
    obsText.textContent = patient.eligibilityNotes;
    obsBlock.append(obsTitle, obsText);
    container.append(obsBlock);
  }
}

function renderHistoryTable(sessions) {
  const body = $('#history-table tbody');
  body.replaceChildren();
  $('#history-table').hidden = !sessions.length;
  $('#history-empty').hidden = sessions.length > 0;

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

    const actionsCell = document.createElement('td');
    const wrap = document.createElement('span');
    wrap.className = 'table-actions';

    const chartBtn = button('Ver gráfica', 'btn small', () => openSessionChartModal(session.id, index + 1));
    chartBtn.setAttribute('aria-label', `Ver gráfica SUDS de la sesión ${index + 1}`);

    const link = document.createElement('a');
    link.href = `/api/sessions/${session.id}/export.csv`;
    link.textContent = 'CSV';
    link.setAttribute('aria-label', `Exportar CSV de la sesión ${index + 1}`);

    wrap.append(chartBtn, link);
    actionsCell.append(wrap);
    row.append(actionsCell);
    body.prepend(row);
  });
}

function renderRegressionBar(element, regression, unitLabel) {
  const info = describeRegression(regression, unitLabel);
  if (!info) {
    element.hidden = true;
    element.replaceChildren();
    return;
  }
  element.hidden = false;
  element.innerHTML = `
    <span class="regression-pill" data-trend="${info.trend}">${escapeHtml(info.trendLabel)}</span>
    <span>Pendiente: <strong>${escapeHtml(info.slopeText)}</strong> · Ajuste: <strong>${escapeHtml(info.r2Text)}</strong> · Puntos: ${regression.count}</span>`;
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
  if (!points.length) {
    $('#progress-regression-summary').hidden = true;
    return;
  }
  state.progressChart ??= new ProgressChart($('#progress-chart'), {
    onRegression: (regression) => renderRegressionBar($('#progress-regression-summary'), regression, 'sesión'),
  });
  state.progressChart.update(points);
}

$('#back-to-patients').addEventListener('click', () => showView('start'));
$('#patient-start').addEventListener('click', () => state.patient && startSessionFor(state.patient));
$('#patient-edit').addEventListener('click', () => state.patient && openPatientModal(state.patient));
$('#patient-edit-screening').addEventListener('click', () => state.patient && openPatientModal(state.patient));
$('#patient-delete').addEventListener('click', () => state.patient && deletePatient(state.patient));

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

// ---------- Modal Gráfica Histórica de Sesión ----------

async function openSessionChartModal(sessionId, sessionNumber) {
  let details;
  try {
    details = await requestJson(`/api/sessions/${encodeURIComponent(sessionId)}`);
  } catch (error) {
    alert(error.message);
    return;
  }

  const { session, summary, suds, events } = details;
  $('#session-chart-modal-title').textContent = `Sesión ${sessionNumber} · ${session.patientAlias}`;
  $('#session-chart-modal-meta').textContent =
    `${formatDate(session.startedAt, true)} · ${summary.sudsCount} respuestas SUDS · Promedio ${summary.sudsAverage ?? '—'} · Pico ${summary.sudsPeak ?? '—'}`;
  $('#modal-session-csv').href = `/api/sessions/${session.id}/export.csv`;

  renderLegendInto($('#modal-level-legend'));
  state.modalChart?.destroy();
  state.modalChart = new SudsChart($('#modal-suds-chart'), session.startedAt, {
    staticEndAt: session.endedAt ?? Date.now(),
    onRegression: (regression) => renderRegressionBar($('#modal-regression-summary'), regression, 'min'),
  });
  state.modalChart.loadHistory(suds, events, session.endedAt);

  $('#session-chart-modal').showModal();
}

function closeSessionChartModal() {
  state.modalChart?.destroy();
  state.modalChart = null;
  $('#session-chart-modal').close();
}

$('#session-chart-close').addEventListener('click', closeSessionChartModal);
$('#session-chart-done').addEventListener('click', closeSessionChartModal);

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
    state.chart = new SudsChart($('#suds-chart'), session.startedAt, {
      onRegression: (regression) => renderRegressionBar($('#suds-regression-summary'), regression, 'min'),
    });
    $('#event-log').replaceChildren();
    $('#suds-regression-summary').hidden = true;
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
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'btn';
    btn.dataset.level = level.number;
    btn.innerHTML = `<span>${level.number} · ${escapeHtml(level.name)}</span>`;
    if (level.description) {
      const small = document.createElement('small');
      small.textContent = level.description;
      btn.append(small);
    }
    btn.addEventListener('click', () => {
      send('level.set', { level: level.number });
      log(`Nivel ${level.number} solicitado`);
    });
    container.append(btn);
  }
  highlightLevel(state.vrState?.level ?? 0);
  renderLegend();
}

function renderLegendInto(legend) {
  legend.replaceChildren();
  const entries = [{ number: 0, name: 'Prado (descanso)' }, ...state.levels];
  for (const level of entries) {
    const span = document.createElement('span');
    span.innerHTML = `<i style="background:${LEVEL_COLORS[level.number] ?? LEVEL_COLORS[4]}"></i>${level.number ? `Nivel ${level.number}` : escapeHtml(level.name)}`;
    legend.append(span);
  }
}

function renderLegend() {
  renderLegendInto($('#level-legend'));
}

function highlightLevel(level) {
  for (const btn of document.querySelectorAll('#level-buttons .btn')) {
    btn.setAttribute('aria-pressed', String(Number(btn.dataset.level) === level));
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

renderConditionCheckboxes();
renderStimuli();
renderLevels();
connect();
