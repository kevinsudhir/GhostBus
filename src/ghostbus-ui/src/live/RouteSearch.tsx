import { type FormEvent, useState } from 'react';
import { count, describeDelay } from '../shared/format';
import { statusLooks } from '../shared/statuses';
import type { TrackedBus } from './liveState';
import { Shape } from './Shape';

type Props = {
  /** What was searched for, or null when every route is shown. */
  searched: string | null;
  /** The buses that were found. */
  buses: readonly TrackedBus[];
  onSearch: (route: string | null) => void;
  onSelect: (bus: TrackedBus) => void;
};

export function RouteSearch({ searched, buses, onSearch, onSelect }: Props) {
  const [text, setText] = useState('');

  function submit(event: FormEvent) {
    event.preventDefault();
    onSearch(text.trim() || null);
  }

  function clear() {
    setText('');
    onSearch(null);
  }

  return (
    <search>
      <form className="route-search" onSubmit={submit}>
        <input
          type="search"
          aria-label="Find a route"
          placeholder="Find a route, such as 49"
          value={text}
          onChange={(event) => setText(event.target.value)}
        />
        <button type="submit">Find</button>
      </form>
      {searched !== null && (
        <div className="found">
          <p aria-live="polite">
            {buses.length === 0
              ? `No buses found on route ${searched}.`
              : `${count(buses.length, 'bus', 'buses')} on route ${buses[0]!.route}`}
          </p>
          <button type="button" className="link" onClick={clear}>
            Show all routes
          </button>
          <ul>
            {buses.map((bus) => (
              <li key={bus.id}>
                <button type="button" onClick={() => onSelect(bus)}>
                  <Shape look={statusLooks[bus.status]} />
                  {describeDelay(bus.status, bus.delaySec)}
                </button>
              </li>
            ))}
          </ul>
        </div>
      )}
    </search>
  );
}
