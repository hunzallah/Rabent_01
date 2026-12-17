// Delivery map built on Leaflet. The same file is served by the API site (wwwroot) and the shared Blazor UI.
// "owner" receives invokeMethodAsync("OnMapPinned", latitude, longitude) and ("OnMapFailed").
const assets = new URL("../lib/leaflet/", import.meta.url).href;
let leaflet;
let map;
let marker;

function loadLeaflet() {
    leaflet ??= new Promise((resolve, reject) => {
        const style = document.createElement("link");
        style.rel = "stylesheet";
        style.href = assets + "leaflet.css";
        document.head.appendChild(style);

        const script = document.createElement("script");
        script.src = assets + "leaflet.js";
        script.onload = () => {
            window.L.Icon.Default.imagePath = assets + "images/";
            resolve(window.L);
        };
        script.onerror = () => { leaflet = undefined; reject(new Error("The map could not be loaded.")); };
        document.head.appendChild(script);
    });
    return leaflet;
}

function report(owner, point) {
    const position = point.wrap();
    return owner.invokeMethodAsync("OnMapPinned", Number(position.lat.toFixed(6)), Number(position.lng.toFixed(6)));
}

let mapOwner;

export async function initialize(elementId, settings, owner, latitude, longitude) {
    const L = await loadLeaflet();
    const element = document.getElementById(elementId);
    if (!element) return false;
    disposeMap();
    mapOwner = owner;
    map = L.map(element).setView([settings.defaultLatitude, settings.defaultLongitude], settings.defaultZoom);

    let loaded = false;
    let failed = false;
    L.tileLayer(settings.tileUrl, { attribution: settings.attribution, maxZoom: settings.maxZoom, referrerPolicy: "strict-origin-when-cross-origin" })
        .on("tileload", () => { loaded = true; })
        .on("tileerror", () => {
            if (loaded || failed) return;
            failed = true;
            owner.invokeMethodAsync("OnMapFailed");
        })
        .addTo(map);

    map.on("click", event => {
        place(event.latlng.lat, event.latlng.lng, false);
        report(owner, event.latlng);
    });
    if (latitude != null && longitude != null) place(latitude, longitude, true);
    return true;
}

export function place(latitude, longitude, zoomIn) {
    if (!map) return;
    const point = window.L.latLng(latitude, longitude);
    if (marker) {
        marker.setLatLng(point);
    } else {
        marker = window.L.marker(point, { draggable: true, autoPan: true, alt: "Delivery location" }).addTo(map);
        marker.on("dragend", () => report(mapOwner, marker.getLatLng()));
    }
    if (zoomIn) map.setView(point, Math.max(map.getZoom(), 16)); else map.panTo(point);
}

export function clearPin() {
    marker?.remove();
    marker = undefined;
}

// Resolves to [latitude, longitude], or null when the browser has no position or the customer declined.
export function locate() {
    return new Promise(resolve => {
        if (!navigator.geolocation) { resolve(null); return; }
        navigator.geolocation.getCurrentPosition(
            position => {
                const point = [Number(position.coords.latitude.toFixed(6)), Number(position.coords.longitude.toFixed(6))];
                place(point[0], point[1], true);
                resolve(point);
            },
            () => resolve(null),
            { enableHighAccuracy: true, timeout: 10000 });
    });
}

export function disposeMap() {
    map?.remove();
    map = undefined;
    marker = undefined;
}
