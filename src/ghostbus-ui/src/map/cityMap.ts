import type { Feature, Point } from 'geojson';
import {
  AttributionControl,
  Map as MapLibreMap,
  NavigationControl,
  setWorkerUrl,
  type StyleSpecification,
} from 'maplibre-gl';
import workerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?worker&url';
import { nothingHidden } from '../shared/filter';
import type { Bounds, Selection, TrailPoint } from '../shared/types';
import { addBusLayers, clickableLayers } from './busLayers';
import {
  busFeatures,
  type Emphasis,
  type Frame,
  ghostFeatures,
  highlightedLines,
  locate,
  nearest,
  pointFeature,
  trailCoordinates,
} from './features';
import { createLineStore } from './lines';
import type { Scene } from './scene';

setWorkerUrl(workerUrl);

/** Closer than showing the whole area, because most buses are in the middle. */
const EXTRA_ZOOM = 1;
const SELECTED_ZOOM = 14;

/** Buses move less than a pixel in this time, so moving them on every frame would only slow the map down. */
const MOVE_EVERY_MS = 66;

/** Fingers are less precise than a mouse. */
const CLICK_MARGIN = 10;

const credits =
  '<a href="https://www.bus-data.dft.gov.uk/">Bus Open Data Service</a> ' +
  '(<a href="https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/">OGL v3.0</a>)';

export type Place = { lat: number; lon: number };

export type CityView = Emphasis & { stop: Place | null; trail: readonly TrailPoint[] };

type Options = {
  container: HTMLElement;
  style: StyleSpecification;
  bounds: Bounds;
  scene: Scene;
  onSelect: (selection: Selection | null) => void;
};

/** Draws outside React, because the map changes many times a second. */
export function createCityMap({ container, style, bounds, scene, onSelect }: Options) {
  const map = new MapLibreMap({
    container,
    style,
    bounds,
    attributionControl: false,
    fadeDuration: 0,
    dragRotate: false,
    pitchWithRotate: false,
  });
  map.touchZoomRotate.disableRotation();
  map.zoomTo(map.getZoom() + EXTRA_ZOOM, { animate: false });
  map.addControl(new AttributionControl({ compact: false, customAttribution: credits }));
  map.addControl(new NavigationControl({ showCompass: false }), 'bottom-right');

  const lines = createLineStore();
  const lessMotion = matchMedia('(prefers-reduced-motion: reduce)');
  let view: CityView = { route: null, selection: null, hidden: nothingHidden, stop: null, trail: [] };
  let show: ReturnType<typeof addBusLayers> | undefined;
  let shownLines = '';
  let shownStop: Place | null = null;
  let isMoveNeeded = false;
  let isShowing = false;
  let request = 0;
  let movedAt = 0;

  async function draw() {
    const frame = scene.frame();
    if (!show || !frame || isShowing) {
      return; // Never queue up changes faster than the map can show them.
    }

    isShowing = true;
    try {
      moveToSelection(frame);
      // Ghosts first, so their lines are the first to load.
      const ghosts = ghostFeatures(frame, view, lines.get);
      const buses = busFeatures(frame, view, lines.get);
      await Promise.all([
        show('ghosts', ghosts),
        show('buses', buses),
        drawTrail(frame, show),
        drawRoutes(frame, show),
        drawStop(show),
      ]);
    } finally {
      isShowing = false;
    }
  }

  function moveToSelection(frame: Frame) {
    const place = !isMoveNeeded ? null : view.selection ? locate(view.selection, frame, lines.get) : view.stop;
    isMoveNeeded = false;
    if (place) {
      map.easeTo({ center: [place.lon, place.lat], zoom: Math.max(map.getZoom(), SELECTED_ZOOM), duration: 900 });
    }
  }

  function drawTrail(frame: Frame, redraw: NonNullable<typeof show>) {
    const { selection, trail } = view;
    const bus = selection?.kind === 'bus' ? [...frame.buses].find(({ id }) => id === selection.id) : undefined;
    const coordinates = bus ? trailCoordinates(trail, bus, frame.time, lines.get) : [];
    return redraw('trail', collection(coordinates.length > 1 ? [lineFeature(coordinates)] : []));
  }

  function drawRoutes(frame: Frame, redraw: NonNullable<typeof show>) {
    const loaded = highlightedLines(frame, view)
      .map((id) => lines.get(id))
      .filter((line) => line !== undefined);
    const key = loaded.map((line) => line.id).join();
    if (key === shownLines) {
      return undefined;
    }
    shownLines = key;
    return redraw('routes', collection(loaded.map((line) => lineFeature(line.points))));
  }

  function drawStop(redraw: NonNullable<typeof show>) {
    if (view.stop === shownStop) {
      return undefined;
    }
    shownStop = view.stop;
    return redraw('stop', collection(shownStop ? [pointFeature(shownStop, {})] : []));
  }

  function animate(now = performance.now()) {
    if (now - movedAt >= MOVE_EVERY_MS) {
      movedAt = now;
      void draw();
    }
    request = requestAnimationFrame(animate);
  }

  function chooseMotion() {
    cancelAnimationFrame(request);
    if (lessMotion.matches) {
      void draw(); // After this, buses jump once for each update.
    } else {
      animate();
    }
  }

  map.once('load', () => {
    show = addBusLayers(map);
    chooseMotion();
  });
  map.on('click', ({ point }) => {
    if (!show) {
      return;
    }
    const { x, y } = point;
    const hits = map.queryRenderedFeatures(
      [
        [x - CLICK_MARGIN, y - CLICK_MARGIN],
        [x + CLICK_MARGIN, y + CLICK_MARGIN],
      ],
      { layers: clickableLayers },
    );
    const hit = nearest(hits, point, ({ geometry }) =>
      map.project((geometry as Point).coordinates as [number, number]),
    );
    const kind = hit?.layer.id === 'ghosts' ? 'alert' : 'bus';
    onSelect(hit ? { kind, id: String(hit.properties.id), from: 'map' } : null);
  });
  for (const layer of clickableLayers) {
    map.on('mouseenter', layer, () => (map.getCanvas().style.cursor = 'pointer'));
    map.on('mouseleave', layer, () => (map.getCanvas().style.cursor = ''));
  }
  lessMotion.addEventListener('change', chooseMotion);
  const unsubscribe = scene.subscribe(() => lessMotion.matches && void draw());

  return {
    setView(next: CityView) {
      isMoveNeeded ||= next.selection !== view.selection && next.selection?.from === 'list';
      isMoveNeeded ||= next.stop !== view.stop && next.stop !== null;
      view = next;
      if (lessMotion.matches) {
        void draw();
      }
    },
    remove() {
      cancelAnimationFrame(request);
      lessMotion.removeEventListener('change', chooseMotion);
      unsubscribe();
      map.remove();
    },
  };
}

function lineFeature(coordinates: [number, number][]): Feature {
  return { type: 'Feature', geometry: { type: 'LineString', coordinates }, properties: {} };
}

function collection(features: Feature[]) {
  return { type: 'FeatureCollection' as const, features };
}
