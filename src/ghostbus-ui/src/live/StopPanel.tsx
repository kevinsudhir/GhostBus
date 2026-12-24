import { describeDelay, listRoutes, ukTime } from '../shared/format';
import { ghostLook, statusLooks } from '../shared/statuses';
import type { Departure, Selection, Stop, StopBoard } from '../shared/types';
import { useRefreshed } from '../shared/useRefreshed';
import { Shape } from './Shape';

type Props = {
  stop: Stop;
  /** When the city last changed, to know when to look again. */
  updatedAt: number;
  backTo: string;
  onSelect: (selection: Pick<Selection, 'kind' | 'id'>) => void;
  onClose: () => void;
};

export function StopPanel({ stop, updatedAt, backTo, onSelect, onClose }: Props) {
  const { value: board, hasFailed } = useRefreshed<StopBoard>(`/api/stops/${encodeURIComponent(stop.id)}`, updatedAt);
  return (
    <section aria-label={stop.name}>
      <button type="button" className="link" onClick={onClose}>
        Back to {backTo}
      </button>
      <h2 tabIndex={-1}>{stop.name}</h2>
      <p className="quiet">{listRoutes(stop.routes)}</p>
      <h3 id="next-buses">Next buses</h3>
      {hasFailed && <p>The next buses could not be loaded.</p>}
      {!board && !hasFailed && <p className="quiet">Loading.</p>}
      {board?.departures.length === 0 && <p className="quiet">No buses in the next hour.</p>}
      <ul className="rows" aria-labelledby="next-buses">
        {board?.departures.map((departure) => (
          <li key={`${departure.tripId} ${departure.due}`}>
            <Row departure={departure} onSelect={onSelect} />
          </li>
        ))}
      </ul>
    </section>
  );
}

function Row({ departure, onSelect }: { departure: Departure; onSelect: Props['onSelect'] }) {
  const { route, headsign, due, expected, busId, status, alertId } = departure;
  const look = alertId !== null ? ghostLook : status !== null ? statusLooks[status] : null;
  const content = (
    <>
      <span className="row-shape">{look && <Shape look={look} />}</span>
      <span className="row-text">
        <strong>
          {route}
          {headsign && ` to ${headsign}`}
        </strong>
        <span className="quiet">{describe(departure)}</span>
      </span>
      <time>{ukTime(expected ?? due)}</time>
    </>
  );

  // Only something that is on the map can be opened.
  const target =
    busId !== null
      ? ({ kind: 'bus', id: busId } as const)
      : alertId !== null
        ? ({ kind: 'alert', id: alertId } as const)
        : null;
  return target ? (
    <button type="button" onClick={() => onSelect(target)}>
      {content}
    </button>
  ) : (
    <div className="row">{content}</div>
  );
}

function describe({ due, expected, status, alertId }: Departure): string {
  if (alertId !== null) {
    return 'No sign of this bus';
  }
  if (status === null || expected === null) {
    return status === null ? 'Timetabled time' : describeDelay(status, null);
  }
  const text = describeDelay(status, expected - due);
  return status === 'onTime' ? text : `${text}, due ${ukTime(due)}`;
}
