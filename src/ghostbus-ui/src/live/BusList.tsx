import { useState } from 'react';
import { describeDelay } from '../shared/format';
import { statusLooks } from '../shared/statuses';
import type { TrackedBus } from './liveState';
import { Shape } from './Shape';

const byNumber = new Intl.Collator('en-GB', { numeric: true });

type Props = { buses: readonly TrackedBus[]; onSelect: (bus: TrackedBus) => void };

/** Every bus on the map as a list, for anyone who cannot use the map with a mouse or finger. */
export function BusList({ buses, onSelect }: Props) {
  const [isOpen, setIsOpen] = useState(false);
  return (
    <details className="bus-list" open={isOpen} onToggle={(event) => setIsOpen(event.currentTarget.open)}>
      <summary>Buses as a list ({buses.length})</summary>
      {isOpen && (
        <ul className="rows" aria-label="Buses on the map">
          {buses.toSorted(byRoute).map((bus) => (
            <li key={bus.id}>
              <button type="button" onClick={() => onSelect(bus)}>
                <span className="row-shape">
                  <Shape look={statusLooks[bus.status]} />
                </span>
                <span className="row-text">
                  <strong>{bus.route === null ? 'Unknown route' : `Route ${bus.route}`}</strong>
                  <span className="quiet">{describeDelay(bus.status, bus.delaySec)}</span>
                </span>
              </button>
            </li>
          ))}
        </ul>
      )}
    </details>
  );
}

function byRoute(first: TrackedBus, second: TrackedBus): number {
  const unknownLast = Number(first.route === null) - Number(second.route === null);
  return (
    unknownLast || byNumber.compare(first.route ?? '', second.route ?? '') || byNumber.compare(first.id, second.id)
  );
}
