import { AttributionControl, Map as MapLibreMap, NavigationControl, setWorkerUrl } from 'maplibre-gl';
import 'maplibre-gl/dist/maplibre-gl.css';
import workerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?worker&url';
import { useEffect, useRef, useState } from 'react';
import type { LiveStore } from '../live/liveStore';
import type { Bounds } from '../shared/types';
import { addBusLayers } from './busLayers';
import { busFeatures, ghostFeatures } from './features';
import { createLineStore } from './lines';
import { loadMapStyle } from './mapStyle';

setWorkerUrl(workerUrl);

/** Closer than showing the whole area, because most buses are in the middle. */
const EXTRA_ZOOM = 1;

/** Buses move less than a pixel in this time, so moving them on every frame would only slow the map down. */
const MOVE_EVERY_MS = 66;

const credits = '<a href="https://www.bus-data.dft.gov.uk/">Bus Open Data Service</a>';

type Props = { store: LiveStore; bounds: Bounds };

/** The map draws outside React, because it changes many times a second. */
export function BusMap({ store, bounds }: Props) {
  const [firstBounds] = useState(bounds); // Later pictures of the city must not move or rebuild the map.
  const container = useRef<HTMLDivElement>(null);

  useEffect(() => {
    let stop: (() => void) | undefined;
    let isGone = false;
    void loadMapStyle().then((style) => {
      if (isGone || !container.current) {
        return;
      }

      const map = new MapLibreMap({
        container: container.current,
        style,
        bounds: firstBounds,
        attributionControl: false,
        fadeDuration: 0,
        dragRotate: false,
        pitchWithRotate: false,
      });
      map.touchZoomRotate.disableRotation();
      map.zoomTo(map.getZoom() + EXTRA_ZOOM, { animate: false });
      map.addControl(new AttributionControl({ compact: false, customAttribution: credits }));
      map.addControl(new NavigationControl({ showCompass: false }), 'bottom-right');

      let stopDrawing: (() => void) | undefined;
      map.once('load', () => (stopDrawing = keepDrawing(map, store)));
      stop = () => {
        stopDrawing?.();
        map.remove();
      };
    });

    return () => {
      isGone = true;
      stop?.();
    };
  }, [store, firstBounds]);

  return <div ref={container} className="map" />;
}

function keepDrawing(map: MapLibreMap, store: LiveStore): () => void {
  const lines = createLineStore();
  const show = addBusLayers(map);
  const lessMotion = matchMedia('(prefers-reduced-motion: reduce)');
  let frame = 0;
  let movedAt = 0;
  let isShowing = false;

  function draw() {
    const { city } = store.getState();
    if (!city || isShowing) {
      return; // Never queue up frames faster than the map can show them.
    }
    isShowing = true;
    const time = store.serverTime();
    // Ghosts first, so their lines are the first to load.
    const ghosts = ghostFeatures(city.alerts.values(), time, lines.get);
    const buses = busFeatures(city.buses.values(), time, lines.get);
    void show(buses, ghosts).finally(() => (isShowing = false));
  }

  function animate(now = performance.now()) {
    if (now - movedAt >= MOVE_EVERY_MS) {
      movedAt = now;
      draw();
    }
    frame = requestAnimationFrame(animate);
  }

  function chooseMotion() {
    cancelAnimationFrame(frame);
    if (lessMotion.matches) {
      draw(); // After this, buses jump once for each update.
    } else {
      animate();
    }
  }

  const unsubscribe = store.subscribe(() => lessMotion.matches && draw());
  lessMotion.addEventListener('change', chooseMotion);
  chooseMotion();
  return () => {
    cancelAnimationFrame(frame);
    lessMotion.removeEventListener('change', chooseMotion);
    unsubscribe();
  };
}
