import { venueMapMarkers } from './venue-map.mjs';
import { getDistrict, getWard, sameLocation } from './venue-location.js';

const normalize = (value) =>
  String(value ?? '')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[đĐ]/g, 'd')
    .toLowerCase()
    .trim();
const unrestricted = (value) => !value || value === 'all';

export function publicVenueAreas(venues) {
  const areas = new Map();
  for (const venue of venues.filter((item) => item.isActive === true)) {
    if (!venue.district) continue;
    const city = venue.city || '';
    const key = JSON.stringify([normalize(city), normalize(venue.district)]);
    const area = areas.get(key) || { key, city, district: venue.district, count: 0 };
    area.count++;
    areas.set(key, area);
  }
  return [...areas.values()];
}

export function filterPublicVenueArea(venues, area = {}) {
  return venues.filter(
    (venue) =>
      venue.isActive === true &&
      (unrestricted(area.city) || sameLocation(venue.city, area.city)) &&
      (unrestricted(area.district) || sameLocation(getDistrict(venue), area.district)) &&
      (unrestricted(area.ward) || sameLocation(getWard(venue), area.ward))
  );
}

export function publicVenueMapData(venues, area = {}) {
  const filtered = filterPublicVenueArea(venues, area);
  const markers = venueMapMarkers(filtered).map((marker) => ({
    ...marker,
    detailPath: `/venues/${marker.id}`,
  }));
  return { venues: filtered, markers, missingCoordinates: filtered.length - markers.length };
}

export function searchPublicVenues(venues, query) {
  const term = normalize(query);
  return venues.filter(
    (venue) =>
      !term ||
      normalize(
        [venue.name, venue.address, venue.ward, venue.district, venue.city].filter(Boolean).join(' ')
      ).includes(term)
  );
}

export function groupVenueMarkers(markers, project, radius = 42) {
  const groups = [];
  for (const marker of markers) {
    const point = project(marker.position);
    const group = groups.find((item) => Math.hypot(item.point.x - point.x, item.point.y - point.y) <= radius);
    if (group) group.members.push(marker);
    else groups.push({ key: String(marker.id), position: marker.position, point, members: [marker] });
  }
  return groups.map((group) => ({ ...group, key: group.members.map((marker) => marker.id).join(':') }));
}
