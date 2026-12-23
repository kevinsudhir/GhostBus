import { useState, useSyncExternalStore } from 'react';
import { Link } from 'react-router';
import type { LiveStore } from '../live/liveStore';
import { longDate, percent } from '../shared/format';
import { PageHeader } from '../shared/PageHeader';
import type { ProblemRoutes } from '../shared/types';
import { useLoaded } from '../shared/useLoaded';

export function ProblemRoutesPage({ store }: { store: LiveStore }) {
  const { city } = useSyncExternalStore(store.subscribe, store.getState);
  const [day, setDay] = useState<string | null>(null);
  const result = useLoaded<ProblemRoutes>(`/api/routes/problems${day === null ? '' : `?date=${day}`}`);

  return (
    <main className="report">
      <PageHeader title={city?.city ?? 'GhostBus'} subtitle="Routes" />
      <h2>Routes with most problems</h2>
      {result.state === 'loading' && <output>Loading the routes.</output>}
      {result.state === 'failed' && <output>The routes could not be loaded. Refresh the page to try again.</output>}
      {result.state === 'ready' && result.value.date === null && (
        <p>Nothing to show yet. The first results appear after 15 minutes of data.</p>
      )}
      {result.state === 'ready' && result.value.date !== null && (
        <>
          {result.value.dates.length > 1 ? (
            <select aria-label="Day" value={result.value.date} onChange={(event) => setDay(event.target.value)}>
              {result.value.dates.map((date) => (
                <option key={date} value={date}>
                  {longDate(date)}
                </option>
              ))}
            </select>
          ) : (
            <p className="quiet">{longDate(result.value.date)}</p>
          )}
          <table>
            <thead>
              <tr>
                <th scope="col">Route</th>
                <th scope="col">Possible ghosts</th>
                <th scope="col">On time</th>
              </tr>
            </thead>
            <tbody>
              {result.value.routes.map(({ routeId, route, ghosts, onTimeShare }) => (
                <tr key={routeId}>
                  <th scope="row">
                    <Link to={`/routes/${encodeURIComponent(routeId)}/${result.value.date}`}>Route {route}</Link>
                  </th>
                  <td>{ghosts}</td>
                  <td>{percent(onTimeShare)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </main>
  );
}
