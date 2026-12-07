export const VIETNAM_CENTER = [16.0583, 108.2772];

function coordinate(value, limit) {
  if ((typeof value !== 'number' && typeof value !== 'string') || String(value).trim() === '') return null;
  const number = Number(value);
  return Number.isFinite(number) && Math.abs(number) <= limit ? number : null;
}

export function venuePosition(venue) {
  const latitude = coordinate(venue?.latitude, 90);
  const longitude = coordinate(venue?.longitude, 180);
  return latitude === null || longitude === null ? null : [latitude, longitude];
}

export function parseVenueCoordinates(text) {
  const match = /^(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)$/.exec(text.trim());
  if (!match) return null;
  const position = venuePosition({ latitude: match[1], longitude: match[2] });
  return position ? { latitude: position[0], longitude: position[1] } : null;
}

export function distanceInKm(from, to) {
  if (!Array.isArray(from) || !Array.isArray(to)) return null;
  const [lat1, lon1] = from.map(Number);
  const [lat2, lon2] = to.map(Number);
  if (![lat1, lon1, lat2, lon2].every(Number.isFinite)) return null;
  const radians = (value) => (value * Math.PI) / 180;
  const dLat = radians(lat2 - lat1);
  const dLon = radians(lon2 - lon1);
  const a =
    Math.sin(dLat / 2) ** 2 + Math.cos(radians(lat1)) * Math.cos(radians(lat2)) * Math.sin(dLon / 2) ** 2;
  return 6371 * 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
}

export function formatDistance(distance) {
  if (!Number.isFinite(distance)) return '';
  return distance < 1 ? `${Math.round(distance * 1000)} m` : `${distance.toFixed(1)} km`;
}

export function venueCoordinatePayload(venue) {
  const empty = (value) => value == null || value === '';
  if (empty(venue.latitude) && empty(venue.longitude)) return { latitude: null, longitude: null };
  const position = venuePosition(venue);
  if (!position)
    throw new Error('Vĩ độ phải từ -90 đến 90 và kinh độ từ -180 đến 180. Cần chọn đủ hai tọa độ.');
  return { latitude: position[0], longitude: position[1] };
}

export function venueMapMarkers(venues) {
  if (!Array.isArray(venues)) throw new Error('Dữ liệu cơ sở không hợp lệ.');
  return venues
    .filter((venue) => venue.isActive === true)
    .flatMap((venue) => {
      const position = venuePosition(venue);
      return position
        ? [
            {
              id: venue.id,
              name: venue.name,
              address: venue.address,
              city: venue.city,
              totalCourts: venue.totalCourts,
              position,
            },
          ]
        : [];
    });
}
