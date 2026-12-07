import { useEffect, useMemo, useRef } from 'react';
import { VIETNAM_CENTER, venuePosition, venueMapMarkers } from '@/services/venue-map.mjs';
import { MapboxMap, MapboxMarker, useMapbox, fitMap, lngLat } from './mapbox-map';

function LocationEvents({ position, focusPosition, focusZoom, onChange, disabled }) {
  const map = useMapbox();
  const callback = useRef(onChange);
  const hadLocation = useRef(false);
  callback.current = onChange;
  useEffect(() => {
    const click = (event) => {
      if (disabled || event.originalEvent?.target?.closest(".mapboxgl-marker")) return;
      const location = event.lngLat.wrap();
      callback.current({ latitude: location.lat, longitude: location.lng });
    };
    map.on("click", click);
    return () => map.off("click", click);
  }, [map, disabled]);
  const latitude = (focusPosition || position)?.[0];
  const longitude = (focusPosition || position)?.[1];
  const zoom = focusPosition ? focusZoom : 16;
  useEffect(() => {
    if (latitude != null && longitude != null) {
      hadLocation.current = true;
      map.jumpTo({ center: [longitude, latitude], zoom });
    } else if (hadLocation.current) {
      hadLocation.current = false;
      map.jumpTo({ center: lngLat(VIETNAM_CENTER), zoom: 6 });
    }
  }, [map, latitude, longitude, zoom]);
  return (
    position && (
      <MapboxMarker position={position} label="Vị trí cơ sở" draggable={!disabled} onMove={onChange} />
    )
  );
}

export function VenueLocationPicker({
  latitude,
  longitude,
  onChange,
  disabled = false,
  focusPosition,
  focusZoom = 16,
}) {
  const position = venuePosition({ latitude, longitude });
  return (
    <div className="space-y-2">
      <p className="text-xs text-muted-foreground">Bấm trên bản đồ hoặc kéo ghim để chọn vị trí cơ sở.</p>
      <div
        className="relative isolate z-0 h-72 overflow-hidden rounded-xl border"
        aria-label="Bản đồ chọn vị trí cơ sở"
      >
        <MapboxMap>
          <LocationEvents
            position={position}
            focusPosition={focusPosition}
            focusZoom={focusZoom}
            onChange={onChange}
            disabled={disabled}
          />
        </MapboxMap>
      </div>
      <p aria-live="polite" className="text-xs text-muted-foreground font-mono">
        {position
          ? `Vĩ độ: ${position[0].toFixed(7)} · Kinh độ: ${position[1].toFixed(7)}`
          : "Chưa chọn tọa độ. Bản đồ đang hiển thị Việt Nam."}
      </p>
    </div>
  );
}

function VenueBounds({ markers, defaultZoom }) {
  const map = useMapbox();
  useEffect(() => {
    fitMap(map, markers, defaultZoom);
  }, [map, markers, defaultZoom]);
  return null;
}

export function VenueLocationsMap({ venues, defaultZoom = 5, renderAction }) {
  const markers = useMemo(() => venueMapMarkers(venues), [venues]);
  const missing = venues.filter((venue) => venue.isActive === true).length - markers.length;
  return (
    <div className="space-y-2">
      <div
        className="relative isolate z-0 h-96 overflow-hidden rounded-xl border"
        aria-label="Bản đồ cơ sở toàn quốc"
      >
        <MapboxMap>
          <VenueBounds markers={markers} defaultZoom={defaultZoom} />
          {markers.map((marker) => (
            <MapboxMarker key={marker.id} position={marker.position} label={marker.name}>
              <div className="p-3">
                <strong>{marker.name}</strong>
                <br />
                {marker.address}
                <br />
                {marker.city}
                <br />
                {marker.totalCourts} sân
                {renderAction && (
                  <>
                    <br />
                    {renderAction(marker)}
                  </>
                )}
              </div>
            </MapboxMarker>
          ))}
        </MapboxMap>
      </div>
      <p role="status" className="text-xs text-muted-foreground">
        {markers.length} cơ sở có tọa độ hợp lệ; {missing} cơ sở thiếu hoặc có tọa độ không hợp lệ.
      </p>
      {markers.length === 0 && (
        <p role="status" className="text-sm text-muted-foreground">
          Chưa có cơ sở đang hoạt động có tọa độ hợp lệ.
        </p>
      )}
    </div>
  );
}
