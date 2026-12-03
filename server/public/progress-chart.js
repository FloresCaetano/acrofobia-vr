// Evolución de un paciente entre sesiones: promedio, pico y tendencia lineal (Chart.js).
/* global Chart */
import { computeLinearRegression } from './regression.js';

// Pasos de teal y ámbar elegidos para la superficie oscura (validados: banda de luminosidad,
// separación con daltonismo y contraste >= 3:1). El pico además va punteado, así no depende del color.
const AVERAGE = '#22a196';
const PEAK = '#c07d14';
const REGRESSION = '#ffd47a';
const TEXT = '#b8c4d3';
const GRID = 'rgba(184, 196, 211, 0.12)';
const SURFACE = '#13223a';

export class ProgressChart {
  constructor(canvas, { onRegression = null } = {}) {
    this.sessions = [];
    this.onRegression = onRegression;
    this.chart = new Chart(canvas, {
      type: 'line',
      data: {
        labels: [],
        datasets: [
          dataset('Promedio', AVERAGE, []),
          { ...dataset('Pico', PEAK, []), borderDash: [6, 4] },
          {
            label: 'Tendencia lineal (Promedio)',
            data: [],
            borderColor: REGRESSION,
            backgroundColor: REGRESSION,
            borderWidth: 2.5,
            borderDash: [4, 4],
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
        animation: false,
        interaction: { mode: 'index', intersect: false },
        layout: { padding: { right: 8 } },
        scales: {
          y: {
            min: 0,
            max: 100,
            ticks: { stepSize: 25, color: TEXT, font: { size: 13 } },
            grid: { color: GRID },
            border: { display: false },
            title: { display: true, text: 'SUDS (0–100)', color: TEXT, font: { size: 13 } },
          },
          x: {
            ticks: { color: TEXT, font: { size: 13 }, maxRotation: 0, autoSkip: true },
            grid: { display: false },
          },
        },
        plugins: {
          legend: {
            position: 'top',
            align: 'start',
            labels: { color: TEXT, font: { size: 14 }, boxWidth: 28, boxHeight: 3 },
          },
          tooltip: {
            backgroundColor: '#0b1424',
            borderColor: '#2a4466',
            borderWidth: 1,
            titleColor: '#f4f7fa',
            bodyColor: '#f4f7fa',
            padding: 10,
            callbacks: {
              title: (items) => this.sessions[items[0].dataIndex]?.title ?? '',
              label: (context) => {
                const value = context.parsed.y;
                if (value == null) return '';
                return `${context.dataset.label}: ${Number(value).toFixed(1)}`;
              },
              afterBody: (items) => {
                const summary = this.sessions[items[0].dataIndex]?.summary;
                if (!summary) return '';
                return [`Respuestas: ${summary.sudsCount}`, `Nivel máximo: ${summary.maxLevel === 0 ? 'Prado' : summary.maxLevel ?? '—'}`];
              },
            },
          },
        },
      },
    });
  }

  /** sessions: [{ label, title, summary }] in chronological order. */
  update(sessions) {
    this.sessions = sessions;
    this.chart.data.labels = sessions.map((session) => session.label);
    this.chart.data.datasets[0].data = sessions.map((session) => session.summary.sudsAverage);
    this.chart.data.datasets[1].data = sessions.map((session) => session.summary.sudsPeak);

    const regPoints = sessions
      .map((session, index) => ({ x: index, y: session.summary.sudsAverage }))
      .filter((point) => Number.isFinite(point.y));
    const regression = computeLinearRegression(regPoints, { slopeThreshold: 0.8 });
    this.chart.data.datasets[2].data = regression
      ? sessions.map((_, index) => Math.min(100, Math.max(0, regression.slope * index + regression.intercept)))
      : [];
    this.onRegression?.(regression, sessions);

    this.chart.update();
  }

  destroy() {
    this.chart.destroy();
  }
}

function dataset(label, color, data) {
  return {
    label,
    data,
    borderColor: color,
    backgroundColor: color,
    borderWidth: 2,
    tension: 0.2,
    spanGaps: true,
    pointRadius: 5,
    pointHoverRadius: 7,
    pointBorderColor: SURFACE,
    pointBorderWidth: 2,
  };
}
