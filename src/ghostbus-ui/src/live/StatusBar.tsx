import { useEffect, useState } from 'react';
import { count, describeAge, ukDate, ukTime } from '../shared/format';
import type { LiveState } from './liveState';

type Props = {
  city: LiveState;
  serverTime: () => number;
  /** How many buses the filters leave, or null when nothing is hidden. */
  shown: number | null;
};

export function StatusBar({ city, serverTime, shown }: Props) {
  const [now, setNow] = useState(serverTime);
  useEffect(() => {
    const timer = setInterval(() => setNow(serverTime()), 1_000);
    return () => clearInterval(timer);
  }, [serverTime]);

  const late = [...city.buses.values()].filter(({ status }) => status === 'late' || status === 'veryLate').length;
  const ghosts = [...city.alerts.values()].filter(({ kind }) => kind === 'possibleGhost').length;
  const time = Math.max(now, city.at);
  const counts = [count(city.buses.size, 'bus', 'buses'), `${late} late`, count(ghosts, 'possible ghost')];
  return (
    <div className="status">
      <p>{counts.join(' · ')}</p>
      <p className="quiet">
        {city.mode === 'recorded' ? `Showing ${ukTime(time)} on ${ukDate(time)}` : describeAge(time - city.at)}
      </p>
      <p aria-live="polite">{shown !== null && `Filtered: showing ${count(shown, 'bus', 'buses')}.`}</p>
    </div>
  );
}
