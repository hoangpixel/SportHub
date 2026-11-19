import { useEffect, useMemo, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { MapContainer, Marker, Popup, useMap, useMapEvents } from 'react-leaflet';
import { divIcon, DomEvent } from 'leaflet';
import { MapPin, Plus, Minus, Maximize2 } from 'lucide-react';
import { MapTiles } from '@/components/shared/venue-map';
import { VIETNAM_CENTER } from '@/services/venue-map.mjs';
import { groupVenueMarkers } from '@/services/public-venue-map.mjs';

const courtSymbol = '<svg viewBox="0 0 24 24" width="21" height="21" aria-hidden="true"><rect x="3" y="4" width="18" height="16" rx="3" fill="none" stroke="currentColor" stroke-width="1.7"/><path d="M12 4v16M3 12h18" stroke="currentColor" stroke-width="1.4"/><circle cx="12" cy="12" r="3" fill="none" stroke="currentColor" stroke-width="1.4"/></svg>';
const venueIcon = count => divIcon({ className: 'sporthub-map-marker',
  html: `<span class="sporthub-map-marker__body${count > 1 ? ' sporthub-map-marker__body--cluster' : ''}">${count > 1 ? count : courtSymbol}</span>`,
  iconSize: [38, 44], iconAnchor: [19, 42], popupAnchor: [0, -38] });
const animateMap = () => !window.matchMedia('(prefers-reduced-motion: reduce)').matches;

export function VenuePlaceCard({ venue }) {
  const [imageFailed, setImageFailed] = useState(false);
  const image = venue.imageUrl || venue.image;
  return <article className="venue-place-card">
    <div className="venue-place-card__image">
      {image && !imageFailed ? <img src={image} alt={venue.name} loading="lazy" onError={() => setImageFailed(true)} /> : <MapPin size={28} aria-hidden="true" />}
      <span className="venue-place-card__status"><span />Đang hoạt động</span>
    </div>
    <div className="venue-place-card__body">
      <h3>{venue.name}</h3>
      <p className="venue-place-card__address">{venue.address || 'Chưa cập nhật địa chỉ'}</p>
      <p className="venue-place-card__courts">{venue.totalCourts ?? 0} sân thể thao</p>
      <Link className="venue-place-card__link" to={`/venues/${venue.id}`}>Xem chi tiết <span aria-hidden="true">↗</span></Link>
    </div>
  </article>;
}

function VenueGroup({ group, venuesById, focused }) {
  const marker = useRef(null);
  const map = useMap();
  const containsFocus = group.members.some(item => item.id === focused?.id);
  const label = group.members.length > 1 ? `${group.members.length} cơ sở gần nhau` : group.members[0].name;
  useEffect(() => { marker.current?.getElement()?.setAttribute('aria-label', label); }, [label]);
  useEffect(() => {
    if (containsFocus) marker.current?.openPopup();
  }, [containsFocus, focused?.request]);
  const members = [...group.members].sort((first, second) => Number(second.id === focused?.id) - Number(first.id === focused?.id));
  return <Marker ref={marker} position={group.position} icon={venueIcon(group.members.length)}
    title={label}
    alt={group.members.length > 1 ? `Cụm ${group.members.length} cơ sở` : group.members[0].name}>
    <Popup className="venue-place-popup" maxWidth={300} minWidth={240} autoPanPaddingTopLeft={[12, 115]} autoPanPaddingBottomRight={[64, 55]}>
      {group.members.length > 1 && <div className="venue-place-cluster-heading">
        <strong>{group.members.length} cơ sở tại khu vực này</strong>
        <button type="button" onClick={() => map.fitBounds(group.members.map(item => item.position), { maxZoom: Math.min(19, map.getZoom() + 2), padding: [45, 80], animate: animateMap() })}>Phóng to khu vực</button>
      </div>}
      <div className="venue-place-stack">{members.map(item => <VenuePlaceCard key={item.id} venue={venuesById.get(item.id)} />)}</div>
    </Popup>
  </Marker>;
}

function MapContents({ markers, venues, focused, fitRequest }) {
  const map = useMap();
  const [zoom, setZoom] = useState(map.getZoom());
  const controls = useRef(null);
  useMapEvents({ zoomend: () => setZoom(map.getZoom()) });
  useEffect(() => {
    const observer = new ResizeObserver(() => map.invalidateSize());
    observer.observe(map.getContainer());
    return () => observer.disconnect();
  }, [map]);
  useEffect(() => {
    DomEvent.disableClickPropagation(controls.current);
    DomEvent.disableScrollPropagation(controls.current);
  }, []);
  useEffect(() => {
    const options = { animate: animateMap(), paddingTopLeft: [38, 125], paddingBottomRight: [65, 55], maxZoom: 15 };
    if (markers.length === 1) map.setView(markers[0].position, 15, options);
    else if (markers.length > 1) map.fitBounds(markers.map(marker => marker.position), options);
    else map.setView(VIETNAM_CENTER, 6, options);
  }, [map, markers, fitRequest]);
  useEffect(() => {
    const marker = markers.find(item => item.id === focused?.id);
    if (marker) map.flyTo(marker.position, Math.max(map.getZoom(), 16), { animate: animateMap(), duration: 0.6 });
  }, [map, focused, markers]);
  const groups = useMemo(() => groupVenueMarkers(markers, position => map.project(position, zoom), zoom >= 18 ? 0 : 42), [map, markers, zoom]);
  const venuesById = useMemo(() => new Map(venues.map(venue => [venue.id, venue])), [venues]);
  return <>
    <MapTiles compact />
    {groups.map(group => <VenueGroup key={group.key} group={group} venuesById={venuesById} focused={focused} />)}
    <div ref={controls} className="venue-map-zoom" role="group" aria-label="Điều khiển bản đồ">
      <button type="button" aria-label="Phóng to" disabled={zoom >= map.getMaxZoom()} onClick={() => map.zoomIn()}><Plus size={19} /></button>
      <button type="button" aria-label="Thu nhỏ" disabled={zoom <= map.getMinZoom()} onClick={() => map.zoomOut()}><Minus size={19} /></button>
    </div>
  </>;
}

export function VenueExplorerMap({ markers, venues, focused, fitRequest, onFit }) {
  return <>
    <MapContainer center={VIETNAM_CENTER} zoom={6} zoomControl={false} scrollWheelZoom={false}
      className="venue-explorer__canvas" aria-label="Bản đồ cơ sở SportHub">
      <MapContents markers={markers} venues={venues} focused={focused} fitRequest={fitRequest} />
    </MapContainer>
    <button type="button" className="venue-map-fit" aria-label="Hiển thị tất cả kết quả trên bản đồ" onClick={onFit}>
      <Maximize2 size={17} /><span>Xem toàn cảnh</span>
    </button>
  </>;
}
