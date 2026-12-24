import { ukTime } from '../shared/format';
import { ghostLook, statusLooks } from '../shared/statuses';
import type { Alert, AlertKind } from '../shared/types';
import { Shape } from './Shape';

const looks: Record<AlertKind, typeof ghostLook> = {
  possibleGhost: ghostLook,
  bunching: statusLooks.onTime,
  veryLate: statusLooks.veryLate,
};

type Props = {
  alerts: readonly Alert[];
  selectedId: string | null;
  onSelect: (alert: Alert | null) => void;
  /** What to say when there are no alerts. */
  empty?: string;
};

export function AlertPanel({ alerts, selectedId, onSelect, empty = 'Nothing unusual at the moment.' }: Props) {
  const hasEnded = selectedId !== null && !alerts.some(({ id }) => id === selectedId);
  return (
    <section aria-labelledby="alerts-heading">
      <h2 id="alerts-heading" tabIndex={-1}>
        Alerts
      </h2>
      {hasEnded && <p className="quiet">This alert has ended.</p>}
      {alerts.length === 0 && <p className="quiet">{empty}</p>}
      <ul className="alerts" aria-label="Alerts">
        {alerts.toSorted(byImportance).map((alert) => {
          const isSelected = alert.id === selectedId;
          const start = alert.ghost?.schedule[0]?.[0];
          return (
            <li key={alert.id}>
              <button type="button" aria-expanded={isSelected} onClick={() => onSelect(isSelected ? null : alert)}>
                <span className="alert-shapes">
                  <Shape look={looks[alert.kind]} />
                  {alert.kind === 'bunching' && <Shape look={looks.bunching} />}
                </span>
                <span>
                  <strong>
                    Route {alert.route}
                    {start !== undefined && `, ${ukTime(start)}`}
                  </strong>
                  <span className="quiet">{alert.message}</span>
                </span>
              </button>
              {isSelected && <p className="reason">{reasonFor(alert)}</p>}
            </li>
          );
        })}
      </ul>
    </section>
  );
}

function byImportance(first: Alert, second: Alert): number {
  const ghostsFirst = Number(second.kind === 'possibleGhost') - Number(first.kind === 'possibleGhost');
  return ghostsFirst || second.raisedAt - first.raisedAt;
}

function reasonFor({ kind, ghost, message }: Alert): string {
  switch (kind) {
    case 'possibleGhost': {
      const start = ghost?.schedule[0]?.[0];
      const due = start === undefined ? '' : `Due to start at ${ukTime(start)}. `;
      return `${due}No bus has been matched to this trip. It may not have run, or its tracker may not be working.`;
    }
    case 'bunching':
      return 'These buses should be spread out along the route, but they have stayed close together for several minutes.';
    case 'veryLate':
      return `This bus is ${message} compared with its timetable.`;
  }
}
