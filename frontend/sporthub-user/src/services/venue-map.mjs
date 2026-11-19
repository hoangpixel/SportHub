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

export function venueCoordinatePayload(venue) {
  const empty = value => value == null || value === '';
  if (empty(venue.latitude) && empty(venue.longitude)) return { latitude: null, longitude: null };
  const position = venuePosition(venue);
  if (!position) throw new Error('Vĩ độ phải từ -90 đến 90 và kinh độ từ -180 đến 180. Cần chọn đủ hai tọa độ.');
  return { latitude: position[0], longitude: position[1] };
}

export function venueMapMarkers(venues) {
  if (!Array.isArray(venues)) throw new Error('Dữ liệu cơ sở không hợp lệ.');
  return venues.filter(venue => venue.isActive === true).flatMap(venue => {
    const position = venuePosition(venue);
    return position ? [{ id: venue.id, name: venue.name, address: venue.address,
      city: venue.city, totalCourts: venue.totalCourts, position }] : [];
  });
}
