import type { FeatureCollection } from 'geojson';
import type { ExpressionSpecification, GeoJSONSource, Map as MapLibreMap } from 'maplibre-gl';
import { ghostLook, statusLooks } from '../shared/statuses';

const HIGHLIGHT = '#f4e9c8';
const OUTLINE = '#07120d';
const ICON_SIZE = 28; // CSS pixels
const PIXEL_RATIO = 2;

const sources = ['routes', 'trail', 'stop', 'buses', 'ghosts'] as const;
export type MovingSource = (typeof sources)[number];

export const clickableLayers = ['buses', 'ghosts'];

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

/** Adds everything that moves or changes, and returns a function that redraws one part of it. */
export function addBusLayers(map: MapLibreMap): (source: MovingSource, data: FeatureCollection) => Promise<void> {
  for (const [status, { path, colour }] of Object.entries(statusLooks)) {
    addIcon(map, status, (canvas) => {
      canvas.lineWidth = 3;
      canvas.strokeStyle = OUTLINE;
      canvas.stroke(new Path2D(path));
      canvas.fillStyle = colour;
      canvas.fill(new Path2D(path));
    });
  }
  addIcon(map, 'ghost', (canvas) => {
    canvas.lineWidth = 2.5;
    canvas.strokeStyle = ghostLook.colour;
    canvas.stroke(new Path2D(ghostLook.path));
  });
  addIcon(map, 'stop', (canvas) => {
    // A flag on a pole, with the foot of the pole at the stop.
    const flag = new Path2D('M0 0V-13H10V-6H0');
    canvas.lineWidth = 5;
    canvas.strokeStyle = OUTLINE;
    canvas.stroke(flag);
    canvas.lineWidth = 2;
    canvas.strokeStyle = HIGHLIGHT;
    canvas.stroke(flag);
    canvas.fillStyle = HIGHLIGHT;
    canvas.fill(flag);
  });
  addIcon(map, 'heading', (canvas) => {
    canvas.fillStyle = HIGHLIGHT;
    canvas.fill(new Path2D('M0 -4L4 2L-4 2Z'));
  });

  for (const id of sources) {
    map.addSource(id, { type: 'geojson', data: { type: 'FeatureCollection', features: [] } });
  }

  const round = { 'line-cap': 'round', 'line-join': 'round' } as const;
  map.addLayer({
    id: 'routes',
    type: 'line',
    source: 'routes',
    layout: round,
    paint: { 'line-color': HIGHLIGHT, 'line-width': 2.5, 'line-opacity': 0.45 },
  });
  map.addLayer({
    id: 'trail',
    type: 'line',
    source: 'trail',
    layout: round,
    paint: { 'line-color': HIGHLIGHT, 'line-width': 5, 'line-opacity': 0.9 },
  });
  map.addLayer({
    id: 'ghost-glow',
    type: 'circle',
    source: 'ghosts',
    paint: {
      'circle-radius': 20,
      'circle-blur': 1,
      'circle-color': ghostLook.colour,
      'circle-opacity': ['*', 0.22, ['get', 'opacity']],
    },
  });
  for (const source of ['buses', 'ghosts'] as const) {
    map.addLayer({
      id: `selected-${source}`,
      type: 'circle',
      source,
      filter: ['get', 'selected'],
      paint: {
        'circle-radius': 17,
        'circle-color': HIGHLIGHT,
        'circle-opacity': 0.15,
        'circle-stroke-color': HIGHLIGHT,
        'circle-stroke-width': 2,
      },
    });
  }
  map.addLayer({
    id: 'bus-headings',
    type: 'symbol',
    source: 'buses',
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
    id: 'buses',
    type: 'symbol',
    source: 'buses',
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
    id: 'stop',
    type: 'symbol',
    source: 'stop',
    layout: { 'icon-image': 'stop', 'icon-size': 1.3, 'icon-allow-overlap': true, 'icon-ignore-placement': true },
  });
  map.addLayer({
    id: 'ghosts',
    type: 'symbol',
    source: 'ghosts',
    layout: {
      'icon-image': 'ghost',
      'icon-size': sizeByZoom,
      'icon-allow-overlap': true,
      'icon-ignore-placement': true,
    },
    paint: { 'icon-opacity': ['*', 0.45, ['get', 'opacity']] },
  });

  return (source, data) => map.getSource<GeoJSONSource>(source)!.setData(data);
}

function addIcon(map: MapLibreMap, name: string, draw: (canvas: CanvasRenderingContext2D) => void) {
  const element = document.createElement('canvas');
  const size = ICON_SIZE * PIXEL_RATIO;
  element.width = size;
  element.height = size;
  const canvas = element.getContext('2d')!;
  canvas.scale(PIXEL_RATIO, PIXEL_RATIO);
  canvas.translate(ICON_SIZE / 2, ICON_SIZE / 2);
  canvas.lineJoin = 'round';
  draw(canvas);
  map.addImage(name, canvas.getImageData(0, 0, size, size), { pixelRatio: PIXEL_RATIO });
}
