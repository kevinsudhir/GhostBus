import { type CSSProperties, type PointerEvent, useState } from 'react';
import { ukTime } from '../shared/format';
import type { DelayQuarter } from '../shared/types';

const TICK_MINUTES = 5;
const ON_TIME = { from: -1, to: 5 }; // Minutes, as in the tracker's default settings
const MOST_TIME_LABELS = 5;

/** The middle delay for each quarter of an hour. Gaps mean that no bus reported. */
export function DelayChart({ quarters }: { quarters: readonly DelayQuarter[] }) {
  const [hovered, setHovered] = useState<number | null>(null);

  const minutes = quarters.flatMap(({ medianDelaySec }) => (medianDelaySec === null ? [] : [medianDelaySec / 60]));
  const lowest = Math.floor(Math.min(-TICK_MINUTES, ...minutes) / TICK_MINUTES) * TICK_MINUTES;
  const highest = Math.ceil(Math.max(2 * TICK_MINUTES, ...minutes) / TICK_MINUTES) * TICK_MINUTES;
  const y = (value: number) => ((highest - value) / (highest - lowest)) * 100;
  const x = (index: number) => ((index + 0.5) / quarters.length) * 100;

  const step = Math.max(1, Math.ceil((highest - lowest) / TICK_MINUTES / 5)) * TICK_MINUTES;
  const firstTick = Math.ceil(lowest / step) * step;
  const ticks = Array.from(
    { length: Math.floor((highest - firstTick) / step) + 1 },
    (_, index) => firstTick + index * step,
  );
  const labelEvery = Math.ceil(quarters.length / MOST_TIME_LABELS);
  const selected = hovered === null ? undefined : quarters[hovered];

  function hover({ clientX, currentTarget }: PointerEvent<HTMLDivElement>) {
    const { left, width } = currentTarget.getBoundingClientRect();
    const index = Math.floor(((clientX - left) / width) * quarters.length);
    setHovered(Math.min(quarters.length - 1, Math.max(0, index)));
  }

  return (
    <figure className="delay-chart">
      <div className="chart" aria-hidden="true">
        {ticks.map((tick) => (
          <div key={tick} className={tick === 0 ? 'gridline zero' : 'gridline'} style={{ top: `${y(tick)}%` }}>
            <span>{tick === 0 ? '0 min' : tick}</span>
          </div>
        ))}
        <div className="plot" onPointerMove={hover} onPointerLeave={() => setHovered(null)}>
          <div className="on-time" style={{ top: `${y(ON_TIME.to)}%`, bottom: `${100 - y(ON_TIME.from)}%` }}>
            On time
          </div>
          <svg viewBox="0 0 100 100" preserveAspectRatio="none">
            <path d={pathThrough(quarters, x, y)} vectorEffect="non-scaling-stroke" />
          </svg>
          {quarters.map(
            ({ at, medianDelaySec }, index) =>
              medianDelaySec !== null && (
                <span key={at} className="dot" style={{ left: `${x(index)}%`, top: `${y(medianDelaySec / 60)}%` }} />
              ),
          )}
          {selected && hovered !== null && (
            <div className="crosshair" style={{ left: `${x(hovered)}%` }}>
              <p className="tooltip" style={{ '--shift': `${-x(hovered)}%` } as CSSProperties}>
                <strong>{describeMedian(selected.medianDelaySec)}</strong>
                <span>from {ukTime(selected.at)}</span>
              </p>
            </div>
          )}
        </div>
        <div className="times">
          {quarters.map(
            ({ at }, index) =>
              index % labelEvery === 0 && (
                <span key={at} style={{ left: `${x(index)}%` }}>
                  {ukTime(at)}
                </span>
              ),
          )}
        </div>
      </div>
      <details>
        <summary>Show as a table</summary>
        <table>
          <caption>Middle delay for each quarter of an hour</caption>
          <thead>
            <tr>
              <th scope="col">From</th>
              <th scope="col">Middle delay</th>
            </tr>
          </thead>
          <tbody>
            {quarters.map(({ at, medianDelaySec }) => (
              <tr key={at}>
                <th scope="row">{ukTime(at)}</th>
                <td>{describeMedian(medianDelaySec)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </details>
    </figure>
  );
}

function describeMedian(seconds: number | null): string {
  if (seconds === null) {
    return 'No buses reported';
  }
  const minutes = Number((Math.abs(seconds) / 60).toFixed(1));
  return minutes === 0 ? 'Exactly on time' : `${minutes} min ${seconds < 0 ? 'early' : 'late'}`;
}

/** Starts a new line after every gap, so missing data is never drawn as if it were known. */
function pathThrough(quarters: readonly DelayQuarter[], x: (index: number) => number, y: (value: number) => number) {
  return quarters
    .map(({ medianDelaySec }, index) => {
      if (medianDelaySec === null) {
        return '';
      }
      const isStart = (quarters[index - 1]?.medianDelaySec ?? null) === null;
      return `${isStart ? 'M' : 'L'}${x(index)} ${y(medianDelaySec / 60)}`;
    })
    .join('');
}
