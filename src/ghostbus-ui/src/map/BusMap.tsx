import 'maplibre-gl/dist/maplibre-gl.css';
import { useEffect, useEffectEvent, useRef, useState } from 'react';
import type { Shown } from '../shared/filter';
import type { Bounds, Selection, TrailPoint } from '../shared/types';
import { createCityMap, type Place } from './cityMap';
import { loadMapStyle } from './mapStyle';
import type { Scene } from './scene';

export type BusMapProps = {
  scene: Scene;
  bounds: Bounds;
  /** Fades every other route. */
  route: string | null;
  selection: Selection | null;
  hidden: ReadonlySet<Shown>;
  /** A bus stop to mark. */
  stop: Place | null;
  trail: readonly TrailPoint[];
  onSelect: (selection: Selection | null) => void;
};

export function BusMap({ scene, bounds, route, selection, hidden, stop, trail, onSelect }: BusMapProps) {
  const [firstBounds] = useState(bounds); // Later pictures of the city must not move or rebuild the map.
  const [map, setMap] = useState<ReturnType<typeof createCityMap>>();
  const container = useRef<HTMLDivElement>(null);
  const select = useEffectEvent(onSelect);

  useEffect(() => {
    let created: ReturnType<typeof createCityMap> | undefined;
    let isGone = false;
    void loadMapStyle().then((style) => {
      if (!isGone && container.current) {
        created = createCityMap({
          container: container.current,
          style,
          bounds: firstBounds,
          scene,
          onSelect: (chosen) => select(chosen),
        });
        setMap(created);
      }
    });
    return () => {
      isGone = true;
      created?.remove();
    };
  }, [scene, firstBounds]);

  useEffect(
    () => map?.setView({ route, selection, hidden, stop, trail }),
    [map, route, selection, hidden, stop, trail],
  );

  return <div ref={container} className="map" />;
}
