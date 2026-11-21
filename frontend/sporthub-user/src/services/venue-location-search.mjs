import { venuePosition } from './venue-map.mjs';

export const LOCATION_LOOKUP_DELAY = 650;

export function applyVenueAddressResult(current, result) {
  return venuePosition(current) ? current : result;
}

export function venueAddressParts(address) {
  return { street: String(address.address ?? address.street ?? '').trim(), ward: String(address.ward ?? '').trim(),
    district: String(address.district ?? '').trim(), city: String(address.province ?? address.city ?? '').trim() };
}

export function composeVenueAddress(address) {
  const parts = venueAddressParts(address);
  return [parts.street, parts.ward, parts.district, parts.city].filter(Boolean).join(', ');
}

export function hasSearchableAddress(address) {
  const parts = venueAddressParts(address);
  return parts.street.length >= 5 && parts.city.length >= 2 && (parts.ward.length >= 2 || parts.district.length >= 2);
}

const normalize = value => value.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '')
  .replace(/đ/g, 'd').replace(/[^a-z0-9]+/g, ' ').trim();

export function significantAddressChange(before, after) {
  const previous = venueAddressParts(before);
  const next = venueAddressParts(after);
  if (['ward', 'district', 'city'].some(key => normalize(previous[key]) !== normalize(next[key]))) return true;
  const oldStreet = normalize(previous.street);
  const newStreet = normalize(next.street);
  if (oldStreet.match(/\d+/)?.[0] !== newStreet.match(/\d+/)?.[0]) return true;
  let prefix = 0;
  while (prefix < oldStreet.length && prefix < newStreet.length && oldStreet[prefix] === newStreet[prefix]) prefix++;
  let suffix = 0;
  while (suffix < oldStreet.length - prefix && suffix < newStreet.length - prefix
    && oldStreet[oldStreet.length - suffix - 1] === newStreet[newStreet.length - suffix - 1]) suffix++;
  return Math.max(oldStreet.length, newStreet.length) - prefix - suffix >= 3;
}

export function createVenueLocationSearch({ lookup, onResult, onStatus, schedule = setTimeout, clear = clearTimeout }) {
  let version = 0;
  let timer;
  let request;
  let manualAddress;
  const cache = new Map();
  const cancel = () => {
    version++;
    clear(timer);
    request?.abort();
  };
  return {
    cancel,
    manual(address) {
      cancel();
      manualAddress = venueAddressParts(address);
      onStatus('manual');
    },
    update(address, { open = true, force = false, preserveSaved = false } = {}) {
      cancel();
      if (!open) return onStatus('idle');
      if (!hasSearchableAddress(address)) return onStatus('insufficient');
      if (!force && manualAddress && !significantAddressChange(manualAddress, address)) return onStatus('manual');
      if (!force && preserveSaved) return onStatus('idle');
      const parts = venueAddressParts(address);
      const key = composeVenueAddress(parts);
      const current = version;
      onStatus('waiting');
      timer = schedule(async () => {
        onStatus('loading');
        request = new AbortController();
        try {
          const result = cache.has(key) ? cache.get(key) : await lookup(parts, { signal: request.signal });
          if (current !== version) return;
          if (result != null && !venuePosition(result)) throw new Error('Dịch vụ trả về tọa độ không hợp lệ.');
          cache.set(key, result);
          if (result == null) return onStatus('empty');
          onResult(result);
          onStatus('found');
        } catch (error) {
          if (current === version) onStatus('error', error);
        }
      }, LOCATION_LOOKUP_DELAY);
    }
  };
}
