import { useSyncExternalStore } from 'react';
import { Link, useParams } from 'react-router';
import type { LiveStore } from '../live/liveStore';
import { count, longDate, percent, ukTime } from '../shared/format';
import { PageHeader } from '../shared/PageHeader';
import type { RouteDay } from '../shared/types';
import { useLoaded } from '../shared/useLoaded';
import { DelayChart } from './DelayChart';

export function RoutePage({ store }: { store: LiveStore }) {
  const { city } = useSyncExternalStore(store.subscribe, store.getState);
  const { routeId = '', date = '' } = useParams();
  const day = useLoaded<RouteDay>(`/api/routes/${encodeURIComponent(routeId)}/days/${encodeURIComponent(date)}`);

  return (
    <main className="report">
      <PageHeader title={city?.city ?? 'GhostBus'} subtitle="Routes" />
      <p>
        <Link to="/routes">All routes with problems</Link>
      </p>
      {day.state === 'loading' && <output>Loading the route.</output>}
      {day.state === 'failed' && <output>There are no results for this route on this day.</output>}
      {day.state === 'ready' && <Day day={day.value} />}
    </main>
  );
}

function Day({ day }: { day: RouteDay }) {
  const { route, date, onTimeShare, unclearTrips, quarters, ghosts, bunching } = day;
  return (
    <>
      <h2>Route {route}</h2>
      <p className="quiet">{longDate(date)}</p>
      <p className="share">
        <strong>{percent(onTimeShare)}</strong>
        {onTimeShare !== null && <span>of position updates were on time</span>}
      </p>

      {quarters.length > 0 && (
        <section>
          <h3>Delay through the day</h3>
          <DelayChart quarters={quarters} />
        </section>
      )}

      <section>
        <h3 id="ghosts">Possible ghost buses</h3>
        {ghosts.length === 0 && <p>No possible ghosts on this day.</p>}
        {ghosts.length > 0 && (
          <ul className="stops" aria-labelledby="ghosts">
            {ghosts.map(({ due, result }, index) => (
              <li key={`${due} ${index}`}>
                <span>Due {ukTime(due)}</span>
                <span>{result === 'noSignOfBus' ? 'No sign of a bus for the whole trip' : 'No bus seen so far'}</span>
              </li>
            ))}
          </ul>
        )}
        {unclearTrips > 0 && (
          <p className="quiet">
            {count(unclearTrips, 'trip')} {unclearTrips === 1 ? 'was' : 'were'} unclear, so{' '}
            {unclearTrips === 1 ? 'it is' : 'they are'} not counted as {unclearTrips === 1 ? 'a ghost' : 'ghosts'}.
          </p>
        )}
      </section>

      <section>
        <h3 id="bunching">Buses running together</h3>
        {bunching.length === 0 && <p>No buses were bunched on this day.</p>}
        {bunching.length > 0 && (
          <ul className="stops" aria-labelledby="bunching">
            {bunching.map(({ from, to }, index) => (
              <li key={`${from} ${index}`}>
                {ukTime(from)} to {to === null ? 'now' : ukTime(to)}
              </li>
            ))}
          </ul>
        )}
      </section>
    </>
  );
}
