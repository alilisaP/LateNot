import { setWorkerUrl } from 'maplibre-gl'
import workerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?url'

// MapLibre 6 loads a worker file the bundler cannot see: without this the map stays blank. Import from every map component.
setWorkerUrl(workerUrl)

/** OpenFreeMap's light style (free, no key, OpenStreetMap data); its attribution is shown on the map. */
export const MAP_STYLE = 'https://tiles.openfreemap.org/styles/positron'

/** The initial map centre: Warsaw. */
export const WARSAW = { longitude: 21.0122, latitude: 52.2297, zoom: 11.5 }

/** Collapses MapLibre's wide attribution box to the (i) button. */
export function collapseAttribution(container: HTMLElement | undefined): void {
  container?.querySelector('.maplibregl-ctrl-attrib')?.classList.remove('maplibregl-compact-show')
}
