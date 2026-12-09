import { setWorkerUrl } from 'maplibre-gl'
import workerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?url'

// MapLibre 6 reads map data in a separate worker file. A bundler does not see that file on its own, so without this line the
// build ships no worker and the map stays blank ("Worker failed to load"). Import this module from every map component.
setWorkerUrl(workerUrl)

/**
 * OpenFreeMap's light style: free, no key, OpenStreetMap data. Its attribution ("OpenFreeMap © OpenMapTiles, data from
 * OpenStreetMap") comes with the style and is shown on the map, as the licences require.
 */
export const MAP_STYLE = 'https://tiles.openfreemap.org/styles/positron'

/** Where maps start when there is nothing else to show: the middle of Warsaw. */
export const WARSAW = { longitude: 21.0122, latitude: 52.2297, zoom: 11.5 }

/** Closes the compact attribution that MapLibre opens as a wide box over the map's corner, leaving the (i) button (one tap away, as the licences require). */
export function collapseAttribution(container: HTMLElement | undefined): void {
  container?.querySelector('.maplibregl-ctrl-attrib')?.classList.remove('maplibregl-compact-show')
}
