import { useMemo, useState } from 'react';
import { ChartTooltip } from '../../../components/charts/ChartTooltip';
import { CHART, barPath } from '../../../components/charts/chartTheme';
import { useIntl } from '../../../i18n';
import { formatNumber } from '../../../utils/formatLocale';

export interface CompensationPreviewBar {
  /** Oznaka ispod stupca (ocena ili zarada). */
  label: string;
  tooltipTitle: string;
  monthlyVariable: number;
  annualVariable: number;
  /** Ispod praga prihvatljivog učinka nema varijabile: sivo umesto plavog. */
  muted?: boolean;
}

interface CompensationPreviewChartProps {
  bars: CompensationPreviewBar[];
  currency: string;
  ariaLabel: string;
  /** Naziv vodoravne ose. */
  axisTitle?: string;
  /** Vrednost sa kojom se stupci porede: isprekidana linija. */
  reference?: number;
}

/** Tooltip ne sme da izađe iznad okvira grafikona. */
const TOOLTIP_MIN_Y = 84;
const MUTED_COLOR = '#cbd5e1';
/** Stubac sa vrednošću nula ostaje vidljiv kao tanka crta. */
const ZERO_BAR_HEIGHT = 2;

/** Naziv ide posle vrednosti u tooltipu, pa mu dvotačka ne treba. */
function withoutColon(label: string): string {
  return label.replace(/:\s*$/, '');
}

/** Valuta se uzima iz forme i dok se kuca, a formatAmount prima samo ispravan kod. */
function formatMoney(value: number, currency: string): string {
  return `${formatNumber(value, 0)} ${currency}`;
}

function formatAxisMoney(value: number): string {
  return formatNumber(value, 0);
}

/** Najmanji „lep“ korak koji pokriva opseg, sa blažim zaokruživanjem (niže cifre na osi) */
function stepForAxis(range: number, segments: number): number {
  const minStep = Math.max(range, 1) / segments;
  const exponent = Math.floor(Math.log10(minStep));
  const magnitude = 10 ** exponent;
  const fraction = minStep / magnitude;

  let step: number;
  if (fraction <= 1) step = magnitude;
  else if (fraction <= 2) step = 2 * magnitude;
  else if (fraction <= 2.5) step = 2.5 * magnitude;
  else if (fraction <= 5) step = 5 * magnitude;
  else step = 10 * magnitude;

  if (step * segments < range) {
    if (step === magnitude) step = 2 * magnitude;
    else if (step === 2 * magnitude) step = 2.5 * magnitude;
    else if (step === 2.5 * magnitude) step = 5 * magnitude;
    else step = 10 * magnitude;
  }

  return step;
}

/** Bez negativnih vrednosti uvek tačno 5 oznaka; inače je nula jedna od njih. */
function buildNiceAxisScale(
  minValue: number,
  maxValue: number,
): {
  axisMin: number;
  axisMax: number;
  ticks: number[];
} {
  const tickCount = 5;
  const segments = tickCount - 1;
  const safeMax = Math.max(maxValue, 1);
  const step = stepForAxis(safeMax - Math.min(minValue, 0), segments);
  // Bez tolerancije bi 100.000,0000001 dodalo praznu podelu na vrh ose.
  const steps = (value: number) => Math.ceil(value / step - 1e-6);
  const below = minValue < 0 ? steps(-minValue) : 0;
  const above = minValue < 0 ? steps(safeMax) : segments;

  const ticks = Array.from(
    { length: below + above + 1 },
    (_, index) => (index - below) * step,
  );

  return { axisMin: -below * step, axisMax: above * step, ticks };
}

/** Primer raspodele u panelu pored forme, po oceni ili po zaradi. */
export function CompensationPreviewChart({
  bars,
  currency,
  ariaLabel,
  axisTitle,
  reference,
}: CompensationPreviewChartProps) {
  const { formatMessage } = useIntl();
  const [hover, setHover] = useState<{
    index: number;
    x: number;
    y: number;
    wrapWidth: number;
  } | null>(null);

  const barColor = (bar: CompensationPreviewBar) =>
    bar.muted ? MUTED_COLOR : CHART.primary;

  const {
    axisMin,
    axisMax,
    ticks: axisTicks,
  } = useMemo(() => {
    const values = bars.map((bar) => bar.monthlyVariable);
    return buildNiceAxisScale(
      Math.min(...values, 0),
      Math.max(...values, reference ?? 0),
    );
  }, [bars, reference]);

  const axisRange = Math.max(axisMax - axisMin, 1);
  const width = 520;
  const height = 300;
  const padding = { top: 20, right: 16, bottom: 48, left: 88 };
  const chartWidth = width - padding.left - padding.right;
  const chartHeight = height - padding.top - padding.bottom;
  const groupWidth = chartWidth / bars.length;
  const barWidth = Math.min(40, groupWidth * 0.55);
  const yFor = (value: number) =>
    padding.top + chartHeight - ((value - axisMin) / axisRange) * chartHeight;
  const zeroY = yFor(0);

  function showTooltip(event: React.MouseEvent<SVGRectElement>, index: number) {
    const wrap = event.currentTarget.closest('.analytics-chart__canvas-wrap');
    if (!wrap) return;
    const rect = wrap.getBoundingClientRect();
    setHover({
      index,
      x: event.clientX - rect.left,
      y: Math.max(event.clientY - rect.top, TOOLTIP_MIN_Y),
      wrapWidth: rect.width,
    });
  }

  const hovered = hover ? bars[hover.index] : null;

  return (
    <div className="analytics-chart analytics-chart--panel">
      <div className="analytics-chart__canvas-wrap">
        {hover && hovered && (
          <ChartTooltip
            title={hovered.tooltipTitle}
            rows={[
              {
                label: withoutColon(formatMessage({ id: 'charts.monthly' })),
                value: formatMoney(hovered.monthlyVariable, currency),
                color: barColor(hovered),
              },
              {
                label: withoutColon(formatMessage({ id: 'charts.annual' })),
                value: formatMoney(hovered.annualVariable, currency),
                color: barColor(hovered),
              },
            ]}
            x={hover.x}
            y={hover.y}
            containerWidth={hover.wrapWidth}
          />
        )}

        <svg
          viewBox={`0 0 ${width} ${height}`}
          className="analytics-chart__svg"
          preserveAspectRatio="xMinYMid meet"
          role="img"
          aria-label={ariaLabel}
        >
          <text
            x={12}
            y={padding.top + chartHeight / 2}
            textAnchor="middle"
            className="chart-axis-text"
            transform={`rotate(-90, 12, ${padding.top + chartHeight / 2})`}
          >
            {currency}
          </text>

          {axisTicks.map((value) => {
            const y = yFor(value);
            return (
              <g key={value}>
                <line
                  x1={padding.left}
                  y1={y}
                  x2={width - padding.right}
                  y2={y}
                  stroke={CHART.grid}
                />
                <text
                  x={padding.left - 10}
                  y={y + 4}
                  textAnchor="end"
                  className="chart-axis-text"
                >
                  {formatAxisMoney(value)}
                </text>
              </g>
            );
          })}

          <line
            x1={padding.left}
            y1={zeroY}
            x2={width - padding.right}
            y2={zeroY}
            stroke={CHART.axisText}
            strokeOpacity={0.4}
          />

          {bars.map((bar, index) => {
            const x =
              padding.left + index * groupWidth + (groupWidth - barWidth) / 2;
            const barHeight = Math.max(
              Math.abs(yFor(bar.monthlyVariable) - zeroY),
              ZERO_BAR_HEIGHT,
            );

            return (
              <g key={bar.label}>
                {hover?.index === index && (
                  <rect
                    x={padding.left + index * groupWidth + 4}
                    y={padding.top}
                    width={groupWidth - 8}
                    height={chartHeight}
                    rx={6}
                    fill={CHART.highlight}
                  />
                )}
                <path
                  d={barPath(x, zeroY - barHeight, barWidth, barHeight)}
                  // Negativna vrednost je isti stubac, preslikan ispod nule.
                  transform={
                    bar.monthlyVariable < 0
                      ? `matrix(1 0 0 -1 0 ${2 * zeroY})`
                      : undefined
                  }
                  fill={barColor(bar)}
                />
                <rect
                  x={padding.left + index * groupWidth}
                  y={padding.top}
                  width={groupWidth}
                  height={chartHeight}
                  fill="transparent"
                  onMouseMove={(event) => showTooltip(event, index)}
                  onMouseLeave={() => setHover(null)}
                />
                <text
                  x={x + barWidth / 2}
                  y={padding.top + chartHeight + 22}
                  textAnchor="middle"
                  className="chart-category-text"
                >
                  {bar.label}
                </text>
              </g>
            );
          })}

          {reference !== undefined && (
            <line
              x1={padding.left}
              y1={yFor(reference)}
              x2={width - padding.right}
              y2={yFor(reference)}
              stroke={CHART.marker}
              strokeWidth={1.5}
              strokeDasharray="5 4"
              pointerEvents="none"
            />
          )}

          {axisTitle && (
            <text
              x={padding.left + chartWidth / 2}
              y={height - 6}
              textAnchor="middle"
              className="chart-axis-text"
            >
              {axisTitle}
            </text>
          )}
        </svg>
      </div>
    </div>
  );
}
