import type { ExpressionSpecification, GeoJSONSource, Map as MapLibreMap } from 'maplibre-gl';
import type { BusStatus } from '../shared/types';
import type { busFeatures, ghostFeatures } from './features';

export const statusColours: Record<BusStatus, string> = {
  onTime: '#35d0ba',
  early: '#6db3ff',
  late: '#ffb52e',
  veryLate: '#ff5d52',
  offRoute: '#c08cff',
  notMatched: '#93a39b',
};
const GHOST_COLOUR = '#ffffff';
const HEADING_COLOUR = '#f4e9c8';
const OUTLINE = '#07120d';

const BUSES = 'buses';
const GHOSTS = 'ghosts';
const ICON_SIZE = 28; // CSS pixels
const PIXEL_RATIO = 2;

const sizeByZoom: ExpressionSpecification = ['interpolate', ['linear'], ['zoom'], 10, 0.5, 13, 0.85, 16, 1.3];

/** Late buses are drawn on top, because they matter most. */
const drawOrder: ExpressionSpecification = [
  'match',
  ['get', 'status'],
  'veryLate',
  5,
  'late',
  4,
  'offRoute',
  3,
  'early',
  2,
  'onTime',
  1,
  0,
];

/** Every status has its own shape, so the map does not depend on seeing colours. */
const shapes: Record<BusStatus, (path: CanvasRenderingContext2D) => void> = {
  onTime: (path) => path.arc(0, 0, 6.5, 0, Math.PI * 2),
  early: (path) => polygon(path, [0, -8], [8, 6], [-8, 6]),
  late: (path) => polygon(path, [0, -9], [9, 0], [0, 9], [-9, 0]),
  veryLate: (path) => path.rect(-6.5, -6.5, 13, 13),
  offRoute: (path) => {
    const [arm, half] = [8, 2.3];
    path.rotate(Math.PI / 4);
    polygon(
      path,
      ...([
        [-half, -arm],
        [half, -arm],
        [half, -half],
        [arm, -half],
        [arm, half],
        [half, half],
        [half, arm],
        [-half, arm],
        [-half, half],
        [-arm, half],
        [-arm, -half],
        [-half, -half],
      ] as const),
    );
  },
  notMatched: (path) => path.arc(0, 0, 3.2, 0, Math.PI * 2),
};

/** Adds everything that moves, and returns a function that moves it. */
export function addBusLayers(map: MapLibreMap) {
  for (const [status, shape] of Object.entries(shapes)) {
    addIcon(map, status, (path) => {
      path.beginPath();
      shape(path);
      path.lineWidth = 3;
      path.strokeStyle = OUTLINE;
      path.stroke();
      path.fillStyle = statusColours[status as BusStatus];
      path.fill();
    });
  }
  addIcon(map, 'ghost', (path) => {
    path.beginPath();
    path.arc(0, 0, 9, 0, Math.PI * 2);
    path.lineWidth = 2.5;
    path.strokeStyle = GHOST_COLOUR;
    path.stroke();
  });
  addIcon(map, 'heading', (path) => {
    path.beginPath();
    polygon(path, [0, -4], [4, 2], [-4, 2]);
    path.fillStyle = HEADING_COLOUR;
    path.fill();
  });

  map.addSource(BUSES, { type: 'geojson', data: { type: 'FeatureCollection', features: [] } });
  map.addSource(GHOSTS, { type: 'geojson', data: { type: 'FeatureCollection', features: [] } });

  map.addLayer({
    id: 'ghost-glow',
    type: 'circle',
    source: GHOSTS,
    paint: { 'circle-radius': 20, 'circle-blur': 1, 'circle-color': GHOST_COLOUR, 'circle-opacity': 0.22 },
  });
  map.addLayer({
    id: 'bus-headings',
    type: 'symbol',
    source: BUSES,
    minzoom: 13,
    filter: ['all', ['!=', ['get', 'bearing'], null], ['!=', ['get', 'status'], 'notMatched']],
    layout: {
      'icon-image': 'heading',
      'icon-size': sizeByZoom,
      'icon-offset': [0, -13],
      'icon-rotate': ['get', 'bearing'],
      'icon-rotation-alignment': 'map',
      'icon-allow-overlap': true,
      'icon-ignore-placement': true,
    },
    paint: { 'icon-opacity': ['*', 0.8, ['get', 'opacity']] },
  });
  map.addLayer({
    id: BUSES,
    type: 'symbol',
    source: BUSES,
    layout: {
      'icon-image': ['get', 'status'],
      'icon-size': sizeByZoom,
      'icon-allow-overlap': true,
      'icon-ignore-placement': true,
      'symbol-sort-key': drawOrder,
    },
    paint: { 'icon-opacity': ['get', 'opacity'] },
  });
  map.addLayer({
    id: GHOSTS,
    type: 'symbol',
    source: GHOSTS,
    layout: {
      'icon-image': 'ghost',
      'icon-size': sizeByZoom,
      'icon-allow-overlap': true,
      'icon-ignore-placement': true,
    },
    paint: { 'icon-opacity': 0.45 },
  });

  const buses = map.getSource<GeoJSONSource>(BUSES)!;
  const ghosts = map.getSource<GeoJSONSource>(GHOSTS)!;
  return (busData: ReturnType<typeof busFeatures>, ghostData: ReturnType<typeof ghostFeatures>) =>
    Promise.all([buses.setData(busData), ghosts.setData(ghostData)]);
}

function addIcon(map: MapLibreMap, name: string, draw: (path: CanvasRenderingContext2D) => void) {
  const canvas = document.createElement('canvas');
  const size = ICON_SIZE * PIXEL_RATIO;
  canvas.width = size;
  canvas.height = size;
  const path = canvas.getContext('2d')!;
  path.scale(PIXEL_RATIO, PIXEL_RATIO);
  path.translate(ICON_SIZE / 2, ICON_SIZE / 2);
  path.lineJoin = 'round';
  draw(path);
  map.addImage(name, path.getImageData(0, 0, size, size), { pixelRatio: PIXEL_RATIO });
}

function polygon(path: CanvasRenderingContext2D, ...points: (readonly [x: number, y: number])[]) {
  points.forEach(([x, y], index) => (index === 0 ? path.moveTo(x, y) : path.lineTo(x, y)));
  path.closePath();
}
