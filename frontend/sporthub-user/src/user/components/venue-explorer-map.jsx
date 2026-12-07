import { getDefaultVenueImage } from '@/services/venueService';
import { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { MapPin, Maximize2 } from 'lucide-react';
import mapboxgl from 'mapbox-gl';
import {
  MapboxMap,
  MapboxMarker,
  MapboxUserMarker,
  useMapbox,
  fitMap,
  lngLat,
} from '@/components/shared/mapbox-map';
import { VenueRating } from '@/components/shared/venue-rating';
import { groupVenueMarkers } from '@/services/public-venue-map.mjs';
import { distanceInKm } from '@/services/venue-map.mjs';
const animateMap = () => !window.matchMedia('(prefers-reduced-motion: reduce)').matches;

function clusterPadding(map) {
  const viewport = map.getContainer().getBoundingClientRect();
  const explorer = map.getContainer().closest('.venue-explorer');
  const search = explorer?.querySelector('.venue-map-top')?.getBoundingClientRect();
  const summary = explorer?.querySelector('.venue-map-summary')?.getBoundingClientRect();
  const controls = explorer
    ?.querySelector('.mapboxgl-ctrl-bottom-right .mapboxgl-ctrl-group')
    ?.getBoundingClientRect();
  const fitButton = explorer?.querySelector('.venue-map-fit')?.getBoundingClientRect();
  const markerClearance = 22;

  return {
    top: Math.ceil(
      Math.max(search?.bottom ?? viewport.top, fitButton?.bottom ?? viewport.top) -
        viewport.top +
        markerClearance
    ),
    bottom: Math.ceil(viewport.bottom - (summary?.top ?? viewport.bottom) + markerClearance),
    left: markerClearance,
    right: Math.ceil(viewport.right - (controls?.width ? controls.left : viewport.right) + markerClearance),
  };
}

export function VenuePlaceCard({ venue }) {
  const [imageFailed, setImageFailed] = useState(false);
  const [fallbackFailed, setFallbackFailed] = useState(false);
  const image = (!imageFailed && (venue.imageUrl || venue.image)) || getDefaultVenueImage();
  return (
    <article className="venue-place-card">
      <div className="venue-place-card__image">
        {!fallbackFailed ? (
          <img
            src={image}
            alt={venue.name}
            loading="lazy"
            onError={() =>
              image === getDefaultVenueImage() ? setFallbackFailed(true) : setImageFailed(true)
            }
          />
        ) : (
          <MapPin size={28} aria-hidden="true" />
        )}
        <span className="venue-place-card__status">
          <span />
          Đang hoạt động
        </span>
      </div>
      <div className="venue-place-card__body">
        <h3>{venue.name}</h3>
        <VenueRating averageRating={venue.averageRating} publicReviewCount={venue.publicReviewCount} />
        <p className="venue-place-card__address">{venue.address || 'Chưa cập nhật địa chỉ'}</p>
        {venue.distanceLabel && <p className="venue-place-card__distance">Cách bạn {venue.distanceLabel}</p>}
        <p className="venue-place-card__courts">{venue.totalCourts ?? 0} sân thể thao</p>
        <Link className="venue-place-card__link" to={`/venues/${venue.id}`}>
          Xem chi tiết <span aria-hidden="true">↗</span>
        </Link>
      </div>
    </article>
  );
}

function MapContents({ markers, venues, focused, fitRequest, onClusterZoom, userPosition, userAccuracy }) {
  const map = useMapbox();
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const update = () => setRevision((value) => value + 1);
    map.on('moveend', update);
    map.on('resize', update);
    return () => {
      map.off('moveend', update);
      map.off('resize', update);
    };
  }, [map]);
  useEffect(() => {
    fitMap(map, markers);
  }, [map, markers, fitRequest]);
  useEffect(() => {
    const marker = markers.find((item) => item.id === focused?.id);
    if (marker)
      map.flyTo({
        center: lngLat(marker.position),
        zoom: Math.max(map.getZoom(), 16),
        duration: animateMap() ? 600 : 0,
      });
  }, [map, markers, focused]);
  useEffect(() => {
    if (!userPosition) return;
    let nearest = null;
    let shortest = Infinity;
    for (const marker of markers) {
      const distance = distanceInKm(userPosition, marker.position);
      if (distance != null && distance < shortest) {
        nearest = marker;
        shortest = distance;
      }
    }
    const user = { position: userPosition };
    fitMap(map, nearest ? [user, nearest] : [user]);
  }, [map, markers, userPosition]);
  const groups = useMemo(() => {
    // Keep a result selected from search accessible even if venues share coordinates.
    const selected = markers.find((item) => item.id === focused?.id);
    const nearby = selected ? markers.filter((item) => item.id !== selected.id) : markers;
    const clusters = groupVenueMarkers(
      nearby,
      (position) => map.project(lngLat(position)),
      map.getZoom() >= 18 ? 0 : 42
    );
    return selected
      ? [...clusters, { key: `selected-${selected.id}`, position: selected.position, members: [selected] }]
      : clusters;
  }, [map, markers, revision, focused?.id]);
  const venuesById = useMemo(() => new Map(venues.map((venue) => [venue.id, venue])), [venues]);
  return (
    <>
      {userPosition && <MapboxUserMarker position={userPosition} accuracy={userAccuracy} />}
      {groups.map((group) => {
        const count = group.members.length;
        if (count > 1) {
          return (
            <MapboxMarker
              key={group.key}
              position={group.position}
              count={count}
              label={`Phóng to khu vực có ${count} cơ sở`}
              onClick={() => {
                onClusterZoom();
                const bounds = new mapboxgl.LngLatBounds();
                group.members.forEach((item) => bounds.extend(lngLat(item.position)));
                map.fitBounds(bounds, {
                  padding: clusterPadding(map),
                  retainPadding: false,
                  maxZoom: 19,
                  duration: animateMap() ? 600 : 0,
                });
              }}
            />
          );
        }
        const [item] = group.members;
        return (
          <MapboxMarker
            key={group.key}
            position={group.position}
            label={item.name}
            focused={item.id === focused?.id}
            focusRequest={focused?.request}
          >
            <VenuePlaceCard venue={venuesById.get(item.id)} />
          </MapboxMarker>
        );
      })}
    </>
  );
}

export function VenueExplorerMap({
  markers,
  venues,
  focused,
  fitRequest,
  onFit,
  onClusterZoom,
  userPosition,
  userAccuracy,
}) {
  return (
    <>
      <MapboxMap className="venue-explorer__canvas" label="Bản đồ cơ sở SportHub" scrollZoom={false}>
        <MapContents
          markers={markers}
          venues={venues}
          focused={focused}
          fitRequest={fitRequest}
          onClusterZoom={onClusterZoom}
          userPosition={userPosition}
          userAccuracy={userAccuracy}
        />
      </MapboxMap>
      <button
        type="button"
        className="venue-map-fit"
        aria-label="Hiển thị tất cả kết quả trên bản đồ"
        onClick={onFit}
      >
        <Maximize2 size={17} />
        <span>Xem toàn cảnh</span>
      </button>
    </>
  );
}
