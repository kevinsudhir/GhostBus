import { type FormEvent, useState } from 'react';
import { count, describeDelay, listRoutes } from '../shared/format';
import { statusLooks } from '../shared/statuses';
import type { Stop, StopSearch } from '../shared/types';
import type { Loaded } from '../shared/useLoaded';
import type { TrackedBus } from './liveState';
import { Shape } from './Shape';

type Props = {
  /** What was searched for, or null when nothing was. */
  searched: string | null;
  /** The buses on the route with that name. */
  buses: readonly TrackedBus[];
  /** The stops with that name. */
  stops: Loaded<StopSearch>;
  /** Only the message is left when something that was found is open. */
  isListHidden: boolean;
  onSearch: (text: string | null) => void;
  onSelectBus: (bus: TrackedBus) => void;
  onSelectStop: (stop: Stop) => void;
};

export function Search({ searched, buses, stops, isListHidden, onSearch, onSelectBus, onSelectStop }: Props) {
  const [text, setText] = useState('');
  const found = searched !== null && stops.state === 'ready' ? stops.value.stops : [];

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
      <form className="search" onSubmit={submit}>
        <input
          type="search"
          aria-label="Find a route or bus stop"
          placeholder="Route or bus stop"
          value={text}
          onChange={(event) => setText(event.target.value)}
        />
        <button type="submit">Find</button>
      </form>
      {/* Always here, because screen readers only announce changes to something they already know about. */}
      <p aria-live="polite" className="search-result">
        {searched !== null && describeResult(searched, buses, stops)}
      </p>
      {searched !== null && (
        <button type="button" className="link" onClick={clear}>
          Clear search
        </button>
      )}
      {!isListHidden && buses.length > 0 && searched !== null && (
        <ul className="found-buses" aria-label="Buses found">
          {buses.map((bus) => (
            <li key={bus.id}>
              <button type="button" onClick={() => onSelectBus(bus)}>
                <Shape look={statusLooks[bus.status]} />
                {describeDelay(bus.status, bus.delaySec)}
              </button>
            </li>
          ))}
        </ul>
      )}
      {!isListHidden && found.length > 0 && (
        <ul className="rows" aria-label="Bus stops found">
          {found.map((stop) => (
            <li key={stop.id}>
              <button type="button" className="stacked" onClick={() => onSelectStop(stop)}>
                <strong>{stop.name}</strong>
                <span className="quiet">
                  {listRoutes(stop.routes)}
                  {stop.towards && `, mostly towards ${stop.towards}`}
                </span>
              </button>
            </li>
          ))}
        </ul>
      )}
    </search>
  );
}

function describeResult(searched: string, buses: readonly TrackedBus[], stops: Loaded<StopSearch>): string {
  const results: string[] = [];
  if (buses.length > 0) {
    results.push(`${count(buses.length, 'bus', 'buses')} on route ${buses[0]!.route}.`);
  }
  if (stops.state === 'failed') {
    results.push('Bus stops could not be searched. Try again.');
  } else if (stops.state === 'ready' && stops.value.total > 0) {
    const { total, stops: listed } = stops.value;
    results.push(`${count(total, 'bus stop')} found${listed.length < total ? `. Showing ${listed.length}` : ''}.`);
  }
  if (results.length > 0) {
    return results.join(' ');
  }
  return stops.state === 'loading' ? 'Searching.' : `No buses or bus stops found for “${searched}”.`;
}
