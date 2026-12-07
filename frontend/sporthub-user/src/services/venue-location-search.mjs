import { venuePosition } from './venue-map.mjs';

export const LOCATION_LOOKUP_DELAY = 650;

export function applyVenueAddressResult(current, result) {
  return venuePosition(current) || result.matchLevel !== 'exact' || result.canSave !== true
    ? current
    : result;
}

export function venueAddressParts(address) {
  return {
    street: String(address.address ?? address.street ?? '').trim(),
    ward: String(address.ward ?? '').trim(),
    district: String(address.district ?? '').trim(),
    city: String(address.province ?? address.city ?? '').trim(),
  };
}

export function composeVenueAddress(address) {
  const parts = venueAddressParts(address);
  return [parts.street, parts.ward, parts.district, parts.city].filter(Boolean).join(', ');
}

export function hasSearchableAddress(address) {
  const parts = venueAddressParts(address);
  return (
    parts.street.length >= 5 &&
    parts.city.length >= 2 &&
    (parts.ward.length >= 2 || parts.district.length >= 2)
  );
}

const normalize = (value) =>
  value
    .toLowerCase()
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/g, 'd')
    .replace(/[^a-z0-9]+/g, ' ')
    .trim();

export function venuePinAddressChanged(before, after) {
  const previous = venueAddressParts(before);
  const next = venueAddressParts(after);
  const addressText = (value) => value.split('/').map(normalize).join('/');
  return Object.keys(previous).some((key) => addressText(previous[key]) !== addressText(next[key]));
}

export function createVenueLocationSearch({
  lookup,
  onResult,
  onStatus,
  schedule = setTimeout,
  clear = clearTimeout,
}) {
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
  const run = async (parts, key, current, retry = true) => {
    onStatus('loading');
    request = new AbortController();
    try {
      const result = cache.has(key) ? cache.get(key) : await lookup(parts, { signal: request.signal });
      if (current !== version) return;
      if (result == null) return onStatus('empty');
      if (!venuePosition(result)) throw new Error('Dịch vụ trả về tọa độ không hợp lệ.');
      if (result.canSave === true) {
        if (cache.size >= 32) cache.delete(cache.keys().next().value);
        cache.set(key, result);
      }
      onResult(result);
      onStatus('found');
    } catch (error) {
      if (current !== version) return;
      if (error.response?.status === 429) {
        const seconds = Number(
          error.response.data?.retryAfterSeconds ?? error.response.headers?.['retry-after']
        );
        const wait = Number.isFinite(seconds) && seconds >= 1 ? seconds : 2;
        onStatus('rate-limited', error);
        timer = schedule(
          () => {
            if (current !== version) return;
            if (retry && wait <= 30) return run(parts, key, current, false);
            onStatus('idle');
          },
          Math.min(wait * 1000, 2_147_483_647)
        );
        return;
      }
      onStatus('error', error);
    }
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
      if (!force && manualAddress && !venuePinAddressChanged(manualAddress, address))
        return onStatus('manual');
      if (!force && preserveSaved) return onStatus('idle');
      const parts = venueAddressParts(address);
      const key = composeVenueAddress(parts);
      const current = version;
      onStatus('waiting');
      timer = schedule(() => run(parts, key, current), LOCATION_LOOKUP_DELAY);
    },
  };
}
