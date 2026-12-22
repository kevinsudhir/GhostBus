import type { LayerSpecification, StyleSpecification } from 'maplibre-gl';

const STYLE_ADDRESS = 'https://tiles.openfreemap.org/styles/dark';
const TIMEOUT_MS = 8_000;

/** Deep greens from the old Leeds City Transport livery, quiet enough for the buses to stand out. */
export const mapColours = {
  land: '#0b1a14',
  green: '#0f241a',
  building: '#10231b',
  water: '#143236',
  minorRoad: '#1a3128',
  majorRoad: '#26463a',
  motorway: '#325a4a',
  rail: '#1d352c',
  label: '#7f9a8c',
  place: '#b9c9b8',
} as const;

const recolouring: Record<string, Record<string, unknown>> = {
  background: { 'background-color': mapColours.land },
  water: { 'fill-color': mapColours.water },
  waterway: { 'line-color': mapColours.water },
  water_name: { 'text-color': mapColours.label, 'text-halo-color': mapColours.land },
  landuse_residential: { 'fill-color': mapColours.land },
  landcover_wood: { 'fill-color': mapColours.green, 'fill-pattern': undefined }, // The style's own pattern is missing.
  landuse_park: { 'fill-color': mapColours.green },
  building: { 'fill-color': mapColours.building, 'fill-outline-color': mapColours.minorRoad },
  road_area_pier: { 'fill-color': mapColours.land },
  road_pier: { 'line-color': mapColours.land },
  highway_path: { 'line-color': mapColours.minorRoad },
  highway_minor: { 'line-color': mapColours.minorRoad },
  highway_major_casing: { 'line-color': mapColours.land },
  highway_major_inner: { 'line-color': mapColours.majorRoad },
  highway_major_subtle: { 'line-color': mapColours.majorRoad },
  highway_motorway_casing: { 'line-color': mapColours.land },
  highway_motorway_inner: { 'line-color': mapColours.motorway },
  highway_motorway_subtle: { 'line-color': mapColours.motorway },
  railway: { 'line-color': mapColours.rail },
  railway_minor: { 'line-color': mapColours.rail },
  railway_transit: { 'line-color': mapColours.rail },
  railway_dashline: { 'line-color': mapColours.land },
  railway_minor_dashline: { 'line-color': mapColours.land },
  railway_transit_dashline: { 'line-color': mapColours.land },
  highway_name_other: { 'text-color': mapColours.label, 'text-halo-color': mapColours.land },
  highway_name_motorway: { 'text-color': mapColours.label },
};

const plainStyle: StyleSpecification = {
  version: 8,
  sources: {},
  layers: [{ id: 'background', type: 'background', paint: { 'background-color': mapColours.land } }],
};

/** The street map, or a plain background when it is unavailable. Buses are drawn either way. */
export async function loadMapStyle(
  load: () => Promise<Response> = () => fetch(STYLE_ADDRESS, { signal: AbortSignal.timeout(TIMEOUT_MS) }),
): Promise<StyleSpecification> {
  try {
    const response = await load();
    if (!response.ok) {
      return plainStyle;
    }
    const style = (await response.json()) as StyleSpecification;
    return { ...style, layers: style.layers.map(recolour) };
  } catch {
    return plainStyle;
  }
}

function recolour(layer: LayerSpecification): LayerSpecification {
  const changes = layer.id.startsWith('place_')
    ? { 'text-color': mapColours.place, 'text-halo-color': mapColours.land }
    : recolouring[layer.id];
  if (!changes) {
    return layer;
  }
  const paint = Object.entries({ ...layer.paint, ...changes }).filter(([, value]) => value !== undefined);
  return { ...layer, paint: Object.fromEntries(paint) } as LayerSpecification;
}
