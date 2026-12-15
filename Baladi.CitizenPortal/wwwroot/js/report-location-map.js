(function () {
    var mapElement = document.getElementById('complaint-map');
    var locationInput = document.getElementById('Location');
    var latInput = document.getElementById('Latitude');
    var lngInput = document.getElementById('Longitude');
    var searchInput = document.getElementById('location-search');
    var results = document.getElementById('location-search-results');
    var status = document.getElementById('location-map-status');
    if (!mapElement || !locationInput || typeof L === 'undefined') return;

    var map = L.map(mapElement).setView([33.8938, 35.5018], 12);
    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 19,
        attribution: '&copy; OpenStreetMap'
    }).addTo(map);
    var marker = L.marker([33.8938, 35.5018], { draggable: true }).addTo(map);

    function setStatus(message) {
        if (status) status.textContent = message || '';
    }

    function applyPoint(lat, lng, label) {
        marker.setLatLng([lat, lng]);
        map.setView([lat, lng], Math.max(map.getZoom(), 15));
        if (latInput) latInput.value = lat.toFixed(6);
        if (lngInput) lngInput.value = lng.toFixed(6);
        if (label) locationInput.value = label + ' (' + lat.toFixed(5) + ', ' + lng.toFixed(5) + ')';
        setStatus(label || '');
    }

    async function reverse(lat, lng) {
        setStatus('Looking up this place…');
        try {
            var response = await fetch('/api/places/reverse?lat=' + lat + '&lon=' + lng);
            if (!response.ok) throw new Error('reverse failed');
            var data = await response.json();
            applyPoint(lat, lng, data.display_name || 'Selected location');
        } catch {
            applyPoint(lat, lng, 'Selected location');
            setStatus('Address lookup is unavailable. Coordinates were saved.');
        }
    }

    marker.on('dragend', function () {
        var point = marker.getLatLng();
        reverse(point.lat, point.lng);
    });
    map.on('click', function (event) {
        reverse(event.latlng.lat, event.latlng.lng);
    });

    var form = document.getElementById('report-form');
    if (form) {
        form.addEventListener('submit', function () {
            // Coordinates stay in the address text. Posting them as separate
            // numbers fails when the UI language uses a different decimal separator.
            if (latInput) latInput.removeAttribute('name');
            if (lngInput) lngInput.removeAttribute('name');
        });
    }

    var locate = document.getElementById('btn-use-my-location');
    if (locate) {
        locate.addEventListener('click', function () {
            if (!navigator.geolocation) {
                setStatus('This browser cannot read your location.');
                return;
            }
            setStatus('Requesting your location…');
            navigator.geolocation.getCurrentPosition(function (position) {
                reverse(position.coords.latitude, position.coords.longitude);
            }, function () {
                setStatus('Location permission was denied. Search or click the map instead.');
            }, { enableHighAccuracy: true, timeout: 10000 });
        });
    }

    var timer;
    if (searchInput && results) {
        searchInput.addEventListener('input', function () {
            clearTimeout(timer);
            var query = searchInput.value.trim();
            results.innerHTML = '';
            if (query.length < 2) return;
            timer = setTimeout(async function () {
                try {
                    var response = await fetch('/api/places/search?q=' + encodeURIComponent(query));
                    if (!response.ok) throw new Error('search failed');
                    var places = await response.json();
                    results.innerHTML = '';
                    places.forEach(function (place) {
                        var item = document.createElement('button');
                        item.type = 'button';
                        item.className = 'list-group-item list-group-item-action';
                        item.textContent = place.display_name;
                        item.addEventListener('click', function () {
                            applyPoint(parseFloat(place.lat), parseFloat(place.lon), place.display_name);
                            results.innerHTML = '';
                            searchInput.value = place.display_name;
                        });
                        results.appendChild(item);
                    });
                    if (!places.length) setStatus('No matching places.');
                } catch {
                    setStatus('Place search is unavailable. Click the map or use your location.');
                }
            }, 400);
        });
    }
})();