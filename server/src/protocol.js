// Mensajes JSON con la forma { type, payload, ts }. Ver docs/PROTOCOL.md.

export const Roles = Object.freeze({ VR: 'vr', CONSOLE: 'console' });

export const MessageTypes = Object.freeze({
  HELLO: 'hello',
  ERROR: 'error',
  SESSION_START: 'session.start',
  SESSION_END: 'session.end',
  LEVEL_SET: 'level.set',
  STIMULUS_SET: 'stimulus.set',
  CALM_TRIGGER: 'calm.trigger',
  SUDS_REQUEST: 'suds.request',
  SUDS_CONFIG: 'suds.config',
  SUDS_RESPONSE: 'suds.response',
  SUDS_ACK: 'suds.ack',
  STATE_UPDATE: 'state.update',
  VR_STATUS: 'vr.status',
});

export const STIMULI = Object.freeze(['height', 'wind', 'sway', 'fog', 'sound']);
export const LEVEL_COUNT = 4;
export const SUDS_INTERVAL_RANGE = Object.freeze({ min: 5, max: 600 });

export const ELIGIBILITY_VALUES = Object.freeze(['apt', 'caution', 'not_apt', 'pending']);
export const AGE_RANGES = Object.freeze(['', '18-25', '26-40', '41-60', '60+']);
export const VR_EXPERIENCES = Object.freeze(['', 'none', 'basic', 'frequent']);

export const CLINICAL_CONDITIONS = Object.freeze([
  { key: 'photosensitive_epilepsy', label: 'Epilepsia fotosensible o convulsiones', risk: 'high' },
  { key: 'severe_cardiovascular', label: 'Afección cardiovascular grave o arritmia no controlada', risk: 'high' },
  { key: 'severe_vestibular', label: 'Trastorno vestibular grave o vértigo incapacitante', risk: 'high' },
  { key: 'acute_psychiatric', label: 'Episodio psicótico agudo o disociación severa', risk: 'high' },
  { key: 'motion_sickness', label: 'Mareo por movimiento / cinetosis frecuente', risk: 'moderate' },
  { key: 'migraine_visual', label: 'Migraña frecuente o sensibilidad visual intensa', risk: 'moderate' },
  { key: 'pregnancy', label: 'Embarazo', risk: 'moderate' },
  { key: 'panic_history', label: 'Antecedentes de crisis de pánico severas', risk: 'moderate' },
  { key: 'respiratory_asthma', label: 'Asma o hiperventilación ante estrés agudo', risk: 'moderate' },
]);

export const CLINICAL_CONDITION_KEYS = new Set(CLINICAL_CONDITIONS.map((item) => item.key));

/** Commands a console may send; the server forwards them to the VR client. */
export const CONSOLE_COMMANDS = new Set([
  MessageTypes.LEVEL_SET,
  MessageTypes.STIMULUS_SET,
  MessageTypes.CALM_TRIGGER,
  MessageTypes.SUDS_REQUEST,
  MessageTypes.SUDS_CONFIG,
]);

export function createMessage(type, payload = {}) {
  return { type, payload, ts: Date.now() };
}

export class ProtocolError extends Error {
  constructor(code, message) {
    super(message);
    this.code = code;
  }
}

export function parseMessage(raw) {
  let message;
  try {
    message = JSON.parse(raw);
  } catch {
    throw new ProtocolError('invalid_json', 'El mensaje no es JSON válido.');
  }
  if (!message || typeof message.type !== 'string') {
    throw new ProtocolError('invalid_message', 'Falta el campo "type".');
  }
  if (message.payload == null) message.payload = {};
  if (typeof message.payload !== 'object' || Array.isArray(message.payload)) {
    throw new ProtocolError('invalid_message', '"payload" debe ser un objeto.');
  }
  if (!Number.isFinite(message.ts)) message.ts = Date.now();
  return message;
}

const clamp = (value, min, max) => Math.min(max, Math.max(min, value));

function requireNumber(value, field) {
  const number = Number(value);
  if (!Number.isFinite(number)) {
    throw new ProtocolError('invalid_payload', `"${field}" debe ser un número.`);
  }
  return number;
}

export function sanitizeAlias(alias) {
  const clean = String(alias ?? '').trim().replace(/\s+/g, ' ').slice(0, 40);
  if (!clean) throw new ProtocolError('invalid_payload', 'El alias del paciente es obligatorio.');
  return clean;
}

export const NOTES_MAX_LENGTH = 500;
export const CONDITIONS_OTHER_MAX_LENGTH = 300;
export const ELIGIBILITY_NOTES_MAX_LENGTH = 400;

/** Therapist notes about a patient: optional free text, trimmed and capped. */
export function sanitizeNotes(notes) {
  return String(notes ?? '').trim().replace(/\r\n/g, '\n').slice(0, NOTES_MAX_LENGTH);
}

/** Selected clinical condition keys for VR therapy screening. */
export function sanitizeConditions(value) {
  if (value == null) return [];
  if (!Array.isArray(value)) {
    throw new ProtocolError('invalid_payload', '"conditions" debe ser una lista de claves válidas.');
  }
  const unique = [];
  const seen = new Set();
  for (const item of value) {
    const key = String(item ?? '').trim();
    if (!CLINICAL_CONDITION_KEYS.has(key)) {
      throw new ProtocolError('invalid_payload', `Condición clínica desconocida: "${key}".`);
    }
    if (!seen.has(key)) {
      seen.add(key);
      unique.push(key);
    }
  }
  return unique;
}

export function sanitizeConditionsOther(value) {
  return String(value ?? '').trim().replace(/\r\n/g, '\n').slice(0, CONDITIONS_OTHER_MAX_LENGTH);
}

export function sanitizeEligibility(value) {
  const clean = value == null || value === '' ? 'pending' : String(value).trim();
  if (!ELIGIBILITY_VALUES.includes(clean)) {
    throw new ProtocolError('invalid_payload', `"eligibility" debe ser uno de: ${ELIGIBILITY_VALUES.join(', ')}.`);
  }
  return clean;
}

export function sanitizeEligibilityNotes(value) {
  return String(value ?? '').trim().replace(/\r\n/g, '\n').slice(0, ELIGIBILITY_NOTES_MAX_LENGTH);
}

export function sanitizeAgeRange(value) {
  const clean = value == null ? '' : String(value).trim();
  if (!AGE_RANGES.includes(clean)) {
    throw new ProtocolError('invalid_payload', `"ageRange" debe ser uno de: ${AGE_RANGES.filter(Boolean).join(', ')}.`);
  }
  return clean;
}

export function sanitizeVrExperience(value) {
  const clean = value == null ? '' : String(value).trim();
  if (!VR_EXPERIENCES.includes(clean)) {
    throw new ProtocolError('invalid_payload', `"vrExperience" debe ser uno de: ${VR_EXPERIENCES.filter(Boolean).join(', ')}.`);
  }
  return clean;
}

export function sanitizeBaselineFear(value) {
  if (value == null || value === '') return null;
  const num = Number(value);
  if (!Number.isFinite(num)) {
    throw new ProtocolError('invalid_payload', '"baselineFear" debe ser un número entre 0 y 100.');
  }
  return clamp(Math.round(num), 0, 100);
}

/** Validates and normalizes the payload of a console command. Returns a new payload object. */
export function normalizeCommand(type, payload) {
  switch (type) {
    case MessageTypes.LEVEL_SET: {
      const level = Math.round(requireNumber(payload.level, 'level'));
      if (level < 1 || level > LEVEL_COUNT) {
        throw new ProtocolError('invalid_payload', `"level" debe estar entre 1 y ${LEVEL_COUNT}.`);
      }
      return { level };
    }
    case MessageTypes.STIMULUS_SET: {
      if (!STIMULI.includes(payload.stimulus)) {
        throw new ProtocolError('invalid_payload', `"stimulus" debe ser uno de: ${STIMULI.join(', ')}.`);
      }
      return { stimulus: payload.stimulus, value: clamp(Math.round(requireNumber(payload.value, 'value')), 0, 100) };
    }
    case MessageTypes.SUDS_CONFIG: {
      const seconds = Math.round(requireNumber(payload.intervalSeconds, 'intervalSeconds'));
      return { intervalSeconds: clamp(seconds, SUDS_INTERVAL_RANGE.min, SUDS_INTERVAL_RANGE.max) };
    }
    case MessageTypes.CALM_TRIGGER:
    case MessageTypes.SUDS_REQUEST:
      return { source: 'console' };
    default:
      throw new ProtocolError('unknown_type', `Tipo de mensaje no soportado: ${type}`);
  }
}

/** Validates a SUDS response coming from the VR client. */
export function normalizeSudsResponse(payload) {
  const id = String(payload.id ?? '').trim();
  if (!id) throw new ProtocolError('invalid_payload', 'La respuesta SUDS necesita un "id".');
  const stimuli = {};
  for (const name of STIMULI) {
    const raw = payload.stimuli?.[name];
    stimuli[name] = Number.isFinite(Number(raw)) ? clamp(Number(raw), 0, 100) : null;
  }
  return {
    id,
    value: clamp(Math.round(requireNumber(payload.value, 'value')), 0, 100),
    level: Number.isFinite(Number(payload.level)) ? Math.round(Number(payload.level)) : 0,
    scene: String(payload.scene ?? ''),
    trigger: String(payload.trigger ?? 'auto'),
    answeredAt: Number.isFinite(Number(payload.answeredAt)) ? Number(payload.answeredAt) : Date.now(),
    queued: Boolean(payload.queued),
    stimuli,
  };
}
