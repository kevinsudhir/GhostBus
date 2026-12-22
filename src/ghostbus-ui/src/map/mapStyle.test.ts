import { expect, test } from 'vitest';
import { loadMapStyle, mapColours } from './mapStyle';

const style = {
  version: 8,
  glyphs: 'https://example.test/fonts',
  sources: { openmaptiles: { type: 'vector', url: 'https://example.test/planet' } },
  layers: [
    { id: 'background', type: 'background', paint: { 'background-color': 'black' } },
    { id: 'water', type: 'fill', source: 'openmaptiles', 'source-layer': 'water', paint: { 'fill-color': 'grey' } },
    { id: 'unknown', type: 'line', source: 'openmaptiles', 'source-layer': 'new', paint: { 'line-color': 'grey' } },
  ],
};

test('recolours the street map and keeps everything else', async () => {
  const result = await loadMapStyle(async () => Response.json(style));
  expect(result.sources).toEqual(style.sources);
  expect(result.layers[0]!.paint).toEqual({ 'background-color': mapColours.land });
  expect(result.layers[1]!.paint).toEqual({ 'fill-color': mapColours.water });
  expect(result.layers[2]).toEqual(style.layers[2]);
});

test('draws woods in one colour, because the pattern the style asks for does not exist', async () => {
  const paint = { 'fill-color': 'grey', 'fill-pattern': 'wood-pattern' };
  const woods = { id: 'landcover_wood', type: 'fill', source: 'openmaptiles', 'source-layer': 'landcover', paint };
  const result = await loadMapStyle(async () => Response.json({ ...style, layers: [woods] }));
  expect(result.layers[0]!.paint).toEqual({ 'fill-color': mapColours.green });
});

test.each([
  ['the request fails', () => Promise.reject(new Error('offline'))],
  ['the server has a problem', async () => new Response('', { status: 500 })],
  ['the answer is not a style', async () => new Response('<html>')],
])('uses a plain background when %s', async (_, load) => {
  const result = await loadMapStyle(load);
  expect(result.sources).toEqual({});
  expect(result.layers.map((layer) => layer.type)).toEqual(['background']);
});
