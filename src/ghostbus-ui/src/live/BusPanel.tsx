import { describeDelay, ukTime } from '../shared/format';
import { statusLooks } from '../shared/statuses';
import type { BusDetail } from '../shared/types';
import type { TrackedBus } from './liveState';
import { Shape } from './Shape';

type Props = {
  /** Undefined once the bus has left the map. */
  bus: TrackedBus | undefined;
  detail: BusDetail | null;
  hasFailed: boolean;
  backTo: string;
  onClose: () => void;
};

export function BusPanel({ bus, detail, hasFailed, backTo, onClose }: Props) {
  const route = (bus ?? detail?.bus)?.route;
  const title = route ? `Bus on route ${route}` : 'Bus';
  return (
    <section aria-label={title}>
      <button type="button" className="link" onClick={onClose}>
        Back to {backTo}
      </button>
      <h2 tabIndex={-1}>{title}</h2>
      {bus ? <Details bus={bus} detail={detail} hasFailed={hasFailed} /> : <p>This bus is no longer reporting.</p>}
    </section>
  );
}

function Details({ bus, detail, hasFailed }: { bus: TrackedBus; detail: BusDetail | null; hasFailed: boolean }) {
  return (
    <>
      {detail?.headsign && <p>to {detail.headsign}</p>}
      <p className="bus-status">
        <Shape look={statusLooks[bus.status]} />
        <span>{describeDelay(bus.status, bus.delaySec)}</span>
      </p>
      <p className="quiet">Last reported at {ukTime(bus.at)}</p>
      {hasFailed && <p>The next stops could not be loaded.</p>}
      {detail && detail.nextStops.length > 0 && (
        <>
          <h3 id="next-stops">Next stops, with timetabled times</h3>
          <ol className="stops" aria-labelledby="next-stops">
            {detail.nextStops.map(({ name, due }) => (
              <li key={`${name} ${due}`}>
                <span>{name}</span>
                <time>{ukTime(due)}</time>
              </li>
            ))}
          </ol>
        </>
      )}
    </>
  );
}
