import { useEffect, useMemo, useState } from 'react';
import { MapContainer, TileLayer, Marker, Popup, useMap, useMapEvents } from 'react-leaflet';
import { icon } from 'leaflet';
import markerIcon from 'leaflet/dist/images/marker-icon.png';
import markerIcon2x from 'leaflet/dist/images/marker-icon-2x.png';
import markerShadow from 'leaflet/dist/images/marker-shadow.png';
import venueMarkerRed from './venue-marker-red.svg';
import 'leaflet/dist/leaflet.css';
import { VIETNAM_CENTER, venuePosition, venueMapMarkers } from '@/services/venue-map.mjs';
import { VenueMapLabels } from './venue-map-labels';

const locationIcon = icon({ iconUrl: markerIcon, iconRetinaUrl: markerIcon2x, shadowUrl: markerShadow,
  iconSize: [25, 41], iconAnchor: [12, 41], popupAnchor: [1, -34], shadowSize: [41, 41] });
const venueIcon = icon({ ...locationIcon.options, iconUrl: venueMarkerRed, iconRetinaUrl: venueMarkerRed });

export function MapTiles({ compact = false }) {
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(false);
  const map = useMap();
  useEffect(() => {
    const observer = new ResizeObserver(() => map.invalidateSize());
    observer.observe(map.getContainer());
    return () => observer.disconnect();
  }, [map]);
  return <>
    <VenueMapLabels />
    <TileLayer url="https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png"
      attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
      eventHandlers={{ loading: () => setLoading(true), load: () => setLoading(false), tileerror: () => setError(true) }} />
    {(loading || error) && <div role={error ? 'alert' : 'status'} className={compact ? 'venue-map-tile-status' : 'absolute bottom-7 left-2 right-2 z-[1000] rounded bg-background/95 p-2 text-xs text-foreground'}>
      {error ? 'Một số ô bản đồ chưa tải được. Vị trí cơ sở vẫn được giữ nguyên.' : 'Đang tải bản đồ...'}
    </div>}
  </>;
}

function LocationEvents({ position, focusPosition, onChange, disabled }) {
  const map = useMapEvents({ click: event => {
    const location = event.latlng.wrap();
    if (!disabled) onChange({ latitude: location.lat, longitude: location.lng });
  } });
  const latitude = (focusPosition || position)?.[0];
  const longitude = (focusPosition || position)?.[1];
  useEffect(() => {
    if (latitude != null && longitude != null) map.setView([latitude, longitude], Math.max(15, map.getZoom()));
  }, [map, latitude, longitude]);
  return position && <Marker position={position} icon={locationIcon} draggable={!disabled}
    eventHandlers={{ dragend: event => {
      const location = event.target.getLatLng().wrap();
      onChange({ latitude: location.lat, longitude: location.lng });
    } }} />;
}

export function VenueLocationPicker({ latitude, longitude, onChange, disabled = false, focusPosition }) {
  const position = venuePosition({ latitude, longitude });
  return <div className="space-y-2">
    <p className="text-xs text-muted-foreground">Bấm trên bản đồ hoặc kéo ghim để chọn vị trí cơ sở.</p>
    <div className="relative isolate z-0 h-72 overflow-hidden rounded-xl border" aria-label="Bản đồ chọn vị trí cơ sở">
      <MapContainer center={position || VIETNAM_CENTER} zoom={position ? 15 : 6} style={{ height: '100%', width: '100%' }}>
        <MapTiles />
        <LocationEvents position={position} focusPosition={focusPosition} onChange={onChange} disabled={disabled} />
      </MapContainer>
    </div>
    <p aria-live="polite" className="text-xs text-muted-foreground font-mono">
      {position ? `Vĩ độ: ${position[0].toFixed(7)} · Kinh độ: ${position[1].toFixed(7)}` : 'Chưa chọn tọa độ. Bản đồ đang hiển thị Việt Nam.'}
    </p>
  </div>;
}

function VenueBounds({ markers, defaultZoom }) {
  const map = useMap();
  useEffect(() => {
    if (markers.length === 1) map.setView(markers[0].position, 15);
    else if (markers.length > 1) map.fitBounds(markers.map(marker => marker.position), { padding: [35, 35], maxZoom: 15 });
    else map.setView(VIETNAM_CENTER, defaultZoom);
  }, [map, markers, defaultZoom]);
  return null;
}

export function VenueLocationsMap({ venues, defaultZoom = 5, renderAction }) {
  const markers = useMemo(() => venueMapMarkers(venues), [venues]);
  const missing = venues.filter(venue => venue.isActive === true).length - markers.length;
  return <div className="space-y-2">
    <div className="relative isolate z-0 h-96 overflow-hidden rounded-xl border" aria-label="Bản đồ cơ sở toàn quốc">
      <MapContainer center={VIETNAM_CENTER} zoom={defaultZoom} style={{ height: '100%', width: '100%' }}>
        <MapTiles />
        <VenueBounds markers={markers} defaultZoom={defaultZoom} />
        {markers.map(marker => <Marker key={marker.id} position={marker.position} icon={venueIcon}>
          <Popup><strong>{marker.name}</strong><br />{marker.address}<br />{marker.city}<br />{marker.totalCourts} sân{renderAction && <><br />{renderAction(marker)}</>}</Popup>
        </Marker>)}
      </MapContainer>
    </div>
    <p role="status" className="text-xs text-muted-foreground">{markers.length} cơ sở có tọa độ hợp lệ; {missing} cơ sở thiếu hoặc có tọa độ không hợp lệ.</p>
    {markers.length === 0 && <p role="status" className="text-sm text-muted-foreground">Chưa có cơ sở đang hoạt động có tọa độ hợp lệ.</p>}
  </div>;
}
