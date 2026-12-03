// Gráfica de SUDS en vivo e histórica (Chart.js) con bandas de nivel y regresión lineal.
/* global Chart */
import { computeLinearRegression } from './regression.js';

export const LEVEL_COLORS = {
  0: 'rgba(120, 190, 140, 0.20)',
  1: 'rgba(90, 150, 230, 0.20)',
  2: 'rgba(140, 120, 230, 0.24)',
  3: 'rgba(200, 110, 200, 0.26)',
  4: 'rgba(240, 120, 110, 0.30)',
};

const TEAL = '#2bb3a8';
const REGRESSION = '#ffd47a';
const TEXT = '#b8c4d3';
const GRID = 'rgba(184, 196, 211, 0.15)';

const levelBands = {
  id: 'levelBands',
  beforeDatasetsDraw(chart, _args, options) {
    const { ctx, chartArea, scales } = chart;
    ctx.save();
    for (const band of options.bands ?? []) {
      const from = Math.max(scales.x.getPixelForValue(band.from), chartArea.left);
      const to = Math.min(scales.x.getPixelForValue(band.to), chartArea.right);
      if (to <= from) continue;
      ctx.fillStyle = LEVEL_COLORS[band.level] ?? LEVEL_COLORS[4];
      ctx.fillRect(from, chartArea.top, to - from, chartArea.bottom - chartArea.top);
      if (to - from > 40) {
        ctx.fillStyle = TEXT;
        ctx.font = '600 12px "Atkinson Hyperlegible", system-ui, sans-serif';
        ctx.fillText(band.level ? `N${band.level}` : 'Prado', from + 6, chartArea.top + 16);
      }
    }
    ctx.restore();
  },
};

const sudsColor = (value) => (value >= 70 ? '#f08a7e' : value >= 40 ? '#f2a93b' : TEAL);

export class SudsChart {
  constructor(canvas, startedAt, { staticEndAt = null, onRegression = null } = {}) {
    this.startedAt = startedAt;
    this.staticEndAt = staticEndAt;
    this.onRegression = onRegression;
    this.bands = [];
    this.chart = new Chart(canvas, {
      type: 'line',
      data: {
        datasets: [
          {
            label: 'SUDS',
            data: [],
            borderColor: TEAL,
            backgroundColor: TEAL,
            borderWidth: 2.5,
            tension: 0.22,
            pointRadius: 5.5,
            pointHoverRadius: 7.5,
            pointBackgroundColor: (context) => sudsColor(context.raw?.y ?? 0),
            pointBorderColor: '#0b1424',
            pointBorderWidth: 1.5,
          },
          {
            label: 'Regresión lineal',
            data: [],
            borderColor: REGRESSION,
            backgroundColor: REGRESSION,
            borderWidth: 2.5,
            borderDash: [8, 5],
            tension: 0,
            pointRadius: 0,
            pointHoverRadius: 0,
            fill: false,
          },
        ],
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        animation: { duration: staticEndAt ? 0 : 250 },
        parsing: false,
        scales: {
          x: {
            type: 'linear',
            min: 0,
            max: 5,
            title: { display: true, text: 'Minutos desde el inicio', color: TEXT },
            ticks: { color: TEXT, stepSize: 1 },
            grid: { color: GRID },
          },
          y: {
            min: 0,
            max: 100,
            title: { display: true, text: 'SUDS (0–100)', color: TEXT },
            ticks: { color: TEXT, stepSize: 20 },
            grid: { color: GRID },
          },
        },
        plugins: {
          legend: {
            display: true,
            position: 'top',
            align: 'start',
            labels: { color: TEXT, font: { size: 13 }, boxWidth: 26, boxHeight: 3 },
          },
          levelBands: { bands: this.bands },
          tooltip: {
            callbacks: {
              label: (context) => {
                if (context.datasetIndex === 1) {
                  return `Tendencia lineal: ${context.raw.y.toFixed(1)}`;
                }
                return `SUDS ${context.raw.y} · ${context.raw.level ? `nivel ${context.raw.level}` : 'Prado'}`;
              },
              title: (items) => formatMinutes(items[0].raw.x),
            },
          },
        },
      },
      plugins: [levelBands],
    });
  }

  minutes(ts) {
    return (ts - this.startedAt) / 60000;
  }

  addSuds(response) {
    const data = this.chart.data.datasets[0].data;
    data.push({ x: this.minutes(response.answeredAt), y: response.value, level: response.level });
    data.sort((a, b) => a.x - b.x);
    this.refresh();
  }

  /** Carga una sesión finalizada con sus respuestas SUDS y eventos para reconstruir bandas y regresión. */
  loadHistory(suds = [], events = [], endedAt = null) {
    const lastSudsTs = suds.length ? suds.at(-1).answeredAt : this.startedAt;
    const lastEventTs = events.length ? events.at(-1).ts : this.startedAt;
    this.staticEndAt = endedAt ?? Math.max(this.startedAt + 60000, lastSudsTs, lastEventTs);

    this.bands.length = 0;
    const transitions = extractTransitions(events, suds, this.startedAt);
    for (let i = 0; i < transitions.length; i += 1) {
      const current = transitions[i];
      const nextTs = transitions[i + 1]?.ts ?? this.staticEndAt;
      const from = Math.max(0, this.minutes(current.ts));
      const to = Math.max(from, this.minutes(nextTs));
      this.bands.push({ level: current.level, from, to });
    }

    const data = this.chart.data.datasets[0].data;
    data.length = 0;
    for (const response of suds) {
      data.push({
        x: Math.max(0, this.minutes(response.answeredAt)),
        y: response.value,
        level: response.level,
      });
    }
    data.sort((a, b) => a.x - b.x);
    this.refresh();
  }

  /** Opens a new background band whenever the patient changes level or scene. */
  trackState(vrState) {
    const level = vrState.scene === 'acrophobia' ? vrState.level : 0;
    const now = this.minutes(Date.now());
    const last = this.bands.at(-1);
    if (last && last.level === level) return;
    if (last) last.to = now;
    this.bands.push({ level, from: Math.max(0, now), to: now });
    this.refresh();
  }

  tick() {
    this.refresh();
  }

  refresh() {
    const endTs = this.staticEndAt ?? Date.now();
    const now = Math.max(0, this.minutes(endTs));
    if (!this.staticEndAt) {
      const last = this.bands.at(-1);
      if (last) last.to = now;
    }

    const points = this.chart.data.datasets[0].data;
    this.chart.data.datasets[0].pointRadius = points.length > 30 ? 3.5 : points.length > 15 ? 4.5 : 5.5;

    const regression = computeLinearRegression(points, { slopeThreshold: 0.8 });
    this.chart.data.datasets[1].data = regression ? [regression.start, regression.end] : [];
    this.onRegression?.(regression, points);

    const maxPointX = points.length ? points.at(-1).x : 0;
    const spanMinutes = Math.max(now, maxPointX);
    this.chart.options.scales.x.max = this.staticEndAt
      ? Math.max(1, Math.ceil((spanMinutes + 0.1) * 2) / 2)
      : Math.max(5, Math.ceil(spanMinutes + 0.5));
    this.chart.update('none');
  }

  destroy() {
    this.chart.destroy();
  }
}

function extractTransitions(events, suds, startedAt) {
  const transitions = [];
  const pushLevel = (level, ts) => {
    const last = transitions.at(-1);
    if (!last || last.level !== level) transitions.push({ level, ts });
  };

  for (const event of events) {
    if (event.type === 'state.update') {
      const level = event.payload?.scene === 'acrophobia' ? Number(event.payload.level ?? 0) : 0;
      pushLevel(level, event.ts);
    } else if (event.type === 'level.set' && Number.isFinite(Number(event.payload?.level))) {
      pushLevel(Number(event.payload.level), event.ts);
    } else if (event.type === 'calm.trigger') {
      pushLevel(0, event.ts);
    }
  }

  if (!transitions.length && suds.length) {
    for (const response of suds) {
      pushLevel(response.level ?? 0, Math.min(startedAt, response.answeredAt) === startedAt ? response.answeredAt : startedAt);
    }
    if (transitions.length) transitions[0].ts = startedAt;
  }

  if (transitions.length && transitions[0].ts > startedAt) {
    transitions.unshift({ level: 0, ts: startedAt });
  }
  return transitions;
}

function formatMinutes(minutes) {
  const total = Math.max(0, Math.round(minutes * 60));
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, '0')} desde el inicio`;
}
