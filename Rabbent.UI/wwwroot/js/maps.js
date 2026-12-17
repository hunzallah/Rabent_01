let activeMap = null;

async function loadGoogleMaps(apiKey) {
    if (window.google?.maps) return true;
    if (!apiKey) return false;

    window.__rabbentMapsPromise ??= new Promise((resolve, reject) => {
        window.__rabbentMapsReady = () => resolve(true);
        const script = document.createElement("script");
        script.src = `https://maps.googleapis.com/maps/api/js?key=${encodeURIComponent(apiKey)}&callback=__rabbentMapsReady&v=weekly`;
        script.async = true;
        script.onerror = () => reject(new Error("Google Maps failed to load."));
        document.head.appendChild(script);
    });

    await window.__rabbentMapsPromise;
    return Boolean(window.google?.maps);
}

export async function initialize(elementId, apiKey, dotnet) {
    const element = document.getElementById(elementId);
    if (!element || !(await loadGoogleMaps(apiKey))) return false;

    const map = new google.maps.Map(element, {
        center: { lat: 24.8607, lng: 67.0011 },
        zoom: 12,
        mapTypeControl: false,
        streetViewControl: false,
        fullscreenControl: false
    });
    const marker = new google.maps.Marker({ map, draggable: true });
    const geocoder = new google.maps.Geocoder();

    const selectPoint = async (position) => {
        const latitude = position.lat();
        const longitude = position.lng();
        marker.setPosition(position);
        map.panTo(position);
        let addressLine = null, city = null, state = null, postalCode = null, country = null;
        try {
            const result = await geocoder.geocode({ location: position });
            const components = result.results?.[0]?.address_components ?? [];
            const values = new Map();
            for (const component of components) for (const type of component.types) values.set(type, component.long_name);
            const streetNumber = values.get("street_number");
            const route = values.get("route");
            addressLine = [streetNumber, route].filter(Boolean).join(" ") || result.results?.[0]?.formatted_address || null;
            city = values.get("locality") || values.get("postal_town") || values.get("sublocality_level_1") || null;
            state = values.get("administrative_area_level_1") || null;
            postalCode = values.get("postal_code") || null;
            country = values.get("country") || null;
        } catch { /* coordinates remain usable when reverse geocoding is unavailable */ }
        await dotnet.invokeMethodAsync("SetDeliveryLocation", latitude, longitude, addressLine, city, state, postalCode, country);
    };

    map.addListener("click", event => selectPoint(event.latLng));
    marker.addListener("dragend", event => selectPoint(event.latLng));
    activeMap = { map, marker, selectPoint };
    return true;
}

export async function locate(dotnet) {
    if (!navigator.geolocation) throw new Error("Geolocation is unavailable.");
    const position = await new Promise((resolve, reject) => navigator.geolocation.getCurrentPosition(resolve, reject, {
        enableHighAccuracy: true,
        timeout: 10000,
        maximumAge: 60000
    }));
    const point = { lat: position.coords.latitude, lng: position.coords.longitude };
    if (activeMap) {
        await activeMap.selectPoint(new google.maps.LatLng(point.lat, point.lng));
    } else {
        await dotnet.invokeMethodAsync("SetDeliveryLocation", point.lat, point.lng, null, null, null, null, null);
    }
    return true;
}

export function disposeMap() {
    activeMap = null;
}
