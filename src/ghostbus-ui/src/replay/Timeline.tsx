import { ukTime } from '../shared/format';
import type { Alert } from '../shared/types';

type Props = { from: number; to: number; time: number; alerts: readonly Alert[]; onSeek: (time: number) => void };

/** Arrow keys move one step, which is a minute. The marks repeat what the alerts list says at each time. */
export function Timeline({ from, to, time, alerts, onSeek }: Props) {
  const marked = alerts.filter(({ raisedAt }) => raisedAt >= from && raisedAt <= to);
  return (
    <div className="timeline">
      <div className="marks" aria-hidden="true">
        {marked.map(({ id, kind, raisedAt }) => (
          <span
            key={id}
            className={`mark ${kind}`}
            style={{ left: `${Number((((raisedAt - from) / (to - from)) * 100).toFixed(2))}%` }}
          />
        ))}
      </div>
      <input
        type="range"
        aria-label="Time"
        aria-valuetext={ukTime(time)}
        min={from}
        max={to}
        step={60}
        value={time}
        onChange={(event) => onSeek(Number(event.target.value))}
      />
      <div className="timeline-ends quiet" aria-hidden="true">
        <span>{ukTime(from)}</span>
        <span>{ukTime(to)}</span>
      </div>
    </div>
  );
}
