import { Component, lazy, Suspense, useEffect, useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { venuePosition, venueCoordinatePayload } from '@/services/venue-map.mjs';
import { applyVenueAddressResult, composeVenueAddress, createVenueLocationSearch, hasSearchableAddress, significantAddressChange, venueAddressParts } from '@/services/venue-location-search.mjs';
import { apiError, geocodeVenueAddress } from '@/services/venueService';

// Mapbox requires a browser DOM; do not load it with every shared form/SSR import.
const VenueLocationPicker = lazy(() => import('@/components/shared/venue-map')
  .then(module => ({ default: module.VenueLocationPicker })));

class MapFailureBoundary extends Component {
  state = { failed: false };
  static getDerivedStateFromError() { return { failed: true }; }
  render() {
    return this.state.failed ? <p role="alert">Không mở được bản đồ. Vị trí đã chọn vẫn được giữ nguyên.</p> : this.props.children;
  }
}

export function VenueLocationPanel({ latitude, longitude, address, onChange, disabled = false }) {
  const [open, setOpen] = useState(false);
  const [draft, setDraft] = useState({ latitude, longitude });
  const [suggestion, setSuggestion] = useState(null);
  const [status, setStatus] = useState('idle');
  const [warning, setWarning] = useState('');
  const touched = useRef(false);
  const baseline = useRef(null);
  const callbacks = useRef({});
  callbacks.current = {
    result: result => {
      touched.current = true;
      setSuggestion(result);
      setDraft(current => applyVenueAddressResult(current, result));
    },
    status: (value, error) => {
      setStatus(value);
      setWarning(error ? apiError(error) : '');
    }
  };
  const [search] = useState(() => createVenueLocationSearch({
    lookup: geocodeVenueAddress,
    onResult: result => callbacks.current.result(result),
    onStatus: (value, error) => callbacks.current.status(value, error)
  }));
  const { street, ward, district, city } = venueAddressParts(address);
  useEffect(() => {
    if (!touched.current && !open) setDraft({ latitude, longitude });
  }, [latitude, longitude, open]);
  useEffect(() => {
    const parts = { street, ward, district, city };
    if (!baseline.current && hasSearchableAddress(parts)) baseline.current = parts;
    search.update(parts, { open, preserveSaved: Boolean(venuePosition({ latitude, longitude }))
      && baseline.current && !significantAddressChange(baseline.current, parts) });
    return () => search.cancel();
  }, [search, street, ward, district, city, open, latitude, longitude]);

  const position = venuePosition(draft);
  const saved = venuePosition({ latitude, longitude });
  const selectManually = coordinates => {
    touched.current = true;
    search.manual(address);
    setSuggestion(null);
    setDraft(coordinates);
  };
  const confirm = () => {
    onChange(venueCoordinatePayload(draft));
    touched.current = true;
    setOpen(false);
  };
  return <div className="space-y-2">
    <Button type="button" variant="outline" disabled={disabled} onClick={() => setOpen(value => !value)}>+ Add Location</Button>
    {saved && !open && <p className="font-mono text-xs text-muted-foreground">Latitude: {saved[0].toFixed(7)} · Longitude: {saved[1].toFixed(7)}</p>}
    {open && <section aria-label="Chọn vị trí cơ sở" className="space-y-3 rounded-xl border bg-muted/10 p-3">
      <p className="text-sm">{composeVenueAddress(address) || 'Nhập địa chỉ hoặc chọn trực tiếp trên bản đồ.'}</p>
      <MapFailureBoundary>
        <Suspense fallback={<p role="status">Đang tải bản đồ...</p>}>
        <VenueLocationPicker latitude={draft.latitude} longitude={draft.longitude} onChange={selectManually} disabled={disabled}
          focusPosition={status === 'found' ? venuePosition(suggestion) : null} />
        </Suspense>
      </MapFailureBoundary>
      <p aria-live="polite" className="font-mono text-xs">{position
        ? `Latitude: ${position[0].toFixed(7)} · Longitude: ${position[1].toFixed(7)}` : 'Chưa chọn tọa độ (không bắt buộc).'}</p>
      {['waiting', 'loading'].includes(status) && <p role="status" className="text-xs">Đang tìm vị trí theo địa chỉ...</p>}
      {status === 'insufficient' && <p className="text-xs text-muted-foreground">Nhập số nhà/tên đường, tỉnh/thành và phường/xã hoặc quận/huyện để tìm địa chỉ.</p>}
      {status === 'manual' && <p className="text-xs text-muted-foreground">Đang dùng ghim bạn chọn. Chỉ tự tìm lại khi địa chỉ thay đổi đáng kể.</p>}
      {status === 'empty' && <p role="status" className="text-xs text-warning-text">
        {ward ? `Không tìm thấy địa chỉ khớp với ${ward} trên Mapbox.` : 'Không tìm thấy địa chỉ trên Mapbox.'} Bạn có thể chọn vị trí trực tiếp trên bản đồ.
      </p>}
      {status === 'error' && <p role="alert" className="text-xs text-warning-text">{warning || 'Không tìm được địa chỉ. Vị trí hiện tại được giữ nguyên.'}</p>}
      {suggestion && status === 'found' && <div className="space-y-1 text-xs">
        <p>Tìm thấy: {suggestion.displayName || composeVenueAddress(address)} ({Number(suggestion.latitude).toFixed(7)}, {Number(suggestion.longitude).toFixed(7)}).</p>
        <Button type="button" size="sm" variant="outline" onClick={() => selectManually(suggestion)}>Dùng vị trí từ địa chỉ</Button>
      </div>}
      <Button type="button" size="sm" variant="outline" disabled={disabled || !hasSearchableAddress(address) || status === 'loading'}
        onClick={() => search.update(address, { force: true })}>Tìm theo địa chỉ</Button>
      <p className="text-xs text-muted-foreground">Tra cứu địa chỉ: Mapbox. Địa chỉ được gửi tới dịch vụ bản đồ khi tìm kiếm.</p>
      <div className="flex justify-end gap-2">
        <Button type="button" variant="outline" onClick={() => setOpen(false)}>Hủy</Button>
        <Button type="button" disabled={disabled || !position} onClick={confirm}>Xác nhận vị trí</Button>
      </div>
    </section>}
  </div>;
}
