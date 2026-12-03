// Regresión lineal ordinaria (OLS) para series de ansiedad SUDS.
// Módulo ESM puro sin dependencias del DOM para poder reutilizarlo en navegador y pruebas.

const clamp = (value, min, max) => Math.min(max, Math.max(min, value));

/**
 * Calcula la regresión lineal y = slope * x + intercept sobre puntos { x, y }.
 * Devuelve null si hay menos de 2 puntos válidos o si todos comparten la misma x.
 */
export function computeLinearRegression(points, { slopeThreshold = 0.5 } = {}) {
  const valid = (points ?? []).filter(
    (point) => point && Number.isFinite(point.x) && Number.isFinite(point.y),
  );
  if (valid.length < 2) return null;

  const n = valid.length;
  let sumX = 0;
  let sumY = 0;
  for (const point of valid) {
    sumX += point.x;
    sumY += point.y;
  }
  const meanX = sumX / n;
  const meanY = sumY / n;

  let sxx = 0;
  let sxy = 0;
  let syy = 0;
  for (const point of valid) {
    const dx = point.x - meanX;
    const dy = point.y - meanY;
    sxx += dx * dx;
    sxy += dx * dy;
    syy += dy * dy;
  }
  if (sxx <= 1e-12) return null;

  const slope = sxy / sxx;
  const intercept = meanY - slope * meanX;

  let sse = 0;
  for (const point of valid) {
    const err = point.y - (slope * point.x + intercept);
    sse += err * err;
  }
  const rSquared = syy <= 1e-12 ? 1 : clamp(1 - sse / syy, 0, 1);

  let minX = valid[0].x;
  let maxX = valid[0].x;
  for (const point of valid) {
    if (point.x < minX) minX = point.x;
    if (point.x > maxX) maxX = point.x;
  }

  const startY = clamp(slope * minX + intercept, 0, 100);
  const endY = clamp(slope * maxX + intercept, 0, 100);
  const trend = slope <= -slopeThreshold ? 'down' : slope >= slopeThreshold ? 'up' : 'flat';

  return {
    slope,
    intercept,
    rSquared,
    start: { x: minX, y: startY },
    end: { x: maxX, y: endY },
    delta: endY - startY,
    count: n,
    trend,
  };
}

/**
 * Genera una etiqueta legible de tendencia y estadísticas para la UI.
 */
export function describeRegression(regression, unitLabel = 'min') {
  if (!regression) return null;
  const sign = regression.slope > 0 ? '+' : '';
  const slopeText = `${sign}${regression.slope.toFixed(1)} SUDS/${unitLabel}`;
  const r2Text = `R² = ${regression.rSquared.toFixed(2)}`;
  const trendLabel =
    regression.trend === 'down'
      ? 'Habituación (tendencia a la baja)'
      : regression.trend === 'up'
        ? 'Aumento progresivo'
        : 'Tendencia estable';
  return { slopeText, r2Text, trendLabel, trend: regression.trend };
}
