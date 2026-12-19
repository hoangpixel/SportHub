import { Component, lazy, Suspense, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { parseVenueCoordinates, venuePosition, venueCoordinatePayload } from '@/services/venue-map.mjs';
import {
  applyVenueAddressResult,
  composeVenueAddress,
  createVenueLocationSearch,
  hasSearchableAddress,
  venueAddressParts,
  venuePinAddressChanged,
} from '@/services/venue-location-search.mjs';
import { apiError, geocodeVenueAddress } from '@/services/venueService';

// Mapbox requires a browser DOM; do not load it with every shared form/SSR import.
const VenueLocationPicker = lazy(() =>
  import("@/components/shared/venue-map").then((module) => ({ default: module.VenueLocationPicker }))
);

class MapFailureBoundary extends Component {
  state = { failed: false };
  static getDerivedStateFromError() {
    return { failed: true };
  }
  render() {
    return this.state.failed ? (
      <p role="alert">Không mở được bản đồ. Vị trí đã chọn vẫn được giữ nguyên.</p>
    ) : (
      this.props.children
    );
  }
}

export function VenueLocationPanel({ latitude, longitude, address, onChange, disabled = false }) {
  const [open, setOpen] = useState(false);
  const [draft, setDraft] = useState({ latitude, longitude });
  const [suggestion, setSuggestion] = useState(null);
  const [status, setStatus] = useState("idle");
  const [warning, setWarning] = useState("");
  const [coordinateText, setCoordinateText] = useState("");
  const [coordinateError, setCoordinateError] = useState(false);
  const [showCoordinateInput, setShowCoordinateInput] = useState(false);
  const [previousPin, setPreviousPin] = useState(null);
  const lastConfirmed = useRef({ latitude, longitude });
  const touched = useRef(false);
  const lastAddress = useRef(venueAddressParts(address));
  const callbacks = useRef({});
  callbacks.current = {
    result: (result) => {
      touched.current = true;
      setSuggestion(result);
      setDraft((current) => applyVenueAddressResult(current, result));
    },
    status: (value, error) => {
      setStatus(value);
      const seconds =
        error?.response?.data?.retryAfterSeconds ?? error?.response?.headers?.["retry-after"] ?? 2;
      setWarning(
        value === "rate-limited"
          ? `Dịch vụ đang bận. Thử lại sau ${seconds} giây hoặc chọn vị trí trên bản đồ.`
          : error
            ? apiError(error)
            : ""
      );
    },
  };
  const [search] = useState(() =>
    createVenueLocationSearch({
      lookup: geocodeVenueAddress,
      onResult: (result) => callbacks.current.result(result),
      onStatus: (value, error) => callbacks.current.status(value, error),
    })
  );
  const { street, ward, district, city } = venueAddressParts(address);
  useEffect(() => {
    if (!touched.current && !open) setDraft({ latitude, longitude });
  }, [latitude, longitude, open]);
  useLayoutEffect(() => {
    const parts = { street, ward, district, city };
    const addressChanged = venuePinAddressChanged(lastAddress.current, parts);
    lastAddress.current = parts;
    if (addressChanged) {
      if (venuePosition(lastConfirmed.current)) setPreviousPin(lastConfirmed.current);
      touched.current = false;
      setDraft({ latitude, longitude });
      setSuggestion(null);
      setCoordinateText("");
      setCoordinateError(false);
    }
    lastConfirmed.current = { latitude, longitude };
    search.update(parts, { open, preserveSaved: Boolean(venuePosition({ latitude, longitude })) });
    return () => search.cancel();
  }, [search, street, ward, district, city, open, latitude, longitude]);

  const position = venuePosition(draft);
  const saved = venuePosition({ latitude, longitude });
  const selectManually = (coordinates) => {
    touched.current = true;
    search.manual(address);
    setSuggestion(null);
    setDraft(coordinates);
  };
  const applyCoordinates = () => {
    const coordinates = parseVenueCoordinates(coordinateText);
    setCoordinateError(!coordinates);
    if (!coordinates) return;
    selectManually(coordinates);
    setCoordinateText("");
    setShowCoordinateInput(false);
  };
  const confirm = () => {
    setPreviousPin(null);
    onChange(venueCoordinatePayload(draft));
    touched.current = true;
    setOpen(false);
  };
  return (
    <div className="space-y-2">
      <Button type="button" variant="outline" disabled={disabled} onClick={() => setOpen((value) => !value)}>
        + Add Location
      </Button>
      {saved && !open && (
        <p className="font-mono text-xs text-muted-foreground">
          Latitude: {saved[0].toFixed(7)} · Longitude: {saved[1].toFixed(7)}
        </p>
      )}
      {open && (
        <section aria-label="Chọn vị trí cơ sở" className="space-y-3 rounded-xl border bg-muted/10 p-3">
          <p className="text-sm">
            {composeVenueAddress(address) || "Nhập địa chỉ hoặc chọn trực tiếp trên bản đồ."}
          </p>
          <MapFailureBoundary>
            <Suspense fallback={<p role="status">Đang tải bản đồ...</p>}>
              <VenueLocationPicker
                latitude={draft.latitude}
                longitude={draft.longitude}
                onChange={selectManually}
                disabled={disabled}
                focusPosition={status === "found" ? venuePosition(suggestion) : null}
                focusZoom={
                  suggestion?.matchLevel === "area" ? 12 : suggestion?.matchLevel === "street" ? 14 : 16
                }
              />
            </Suspense>
          </MapFailureBoundary>
          <p aria-live="polite" className="font-mono text-xs">
            {position
              ? `Latitude: ${position[0].toFixed(7)} · Longitude: ${position[1].toFixed(7)}`
              : "Chưa chọn tọa độ (không bắt buộc)."}
          </p>
          {["waiting", "loading"].includes(status) && (
            <p role="status" className="text-xs">
              Đang tìm vị trí theo địa chỉ...
            </p>
          )}
          {status === "insufficient" && (
            <p className="text-xs text-muted-foreground">
              Nhập số nhà/tên đường, tỉnh/thành và phường/xã hoặc quận/huyện để tìm địa chỉ.
            </p>
          )}
          {status === "manual" && <p className="text-xs text-muted-foreground">Đang dùng ghim bạn chọn.</p>}
          {status === "empty" && (
            <p role="status" className="text-xs text-warning-text">
              Chưa tìm được vị trí cho địa chỉ này. Bạn có thể chọn vị trí trên bản đồ hoặc{" "}
              <a
                className="underline"
                target="_blank"
                rel="noopener noreferrer"
                href={`https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(composeVenueAddress(address))}`}
              >
                tra cứu trên Google Maps
              </a>
              .
            </p>
          )}
          {status === "error" && (
            <p role="alert" className="text-xs text-warning-text">
              {warning || "Không tìm được địa chỉ. Vị trí hiện tại được giữ nguyên."}
            </p>
          )}
          {status === "rate-limited" && (
            <p role="status" className="text-xs text-warning-text">
              {warning}
            </p>
          )}
          {suggestion && status === "found" && (
            <div className="space-y-1 text-xs">
              <p>
                {
                  {
                    exact: "Khớp địa chỉ",
                    "address-suggestion": "Địa chỉ gần đúng",
                    street: "Khớp tên đường",
                    area: "Khớp khu vực",
                  }[suggestion.matchLevel]
                }
                {" · "}
                {suggestion.displayName || composeVenueAddress(address)}
              </p>
              {suggestion.canSave === true ? (
                <Button type="button" size="sm" variant="outline" onClick={() => selectManually(suggestion)}>
                  Dùng vị trí từ địa chỉ
                </Button>
              ) : (
                <p className="text-warning-text">
                  Kiểm tra trên bản đồ và bấm vào đúng vị trí cơ sở để đặt ghim.
                </p>
              )}
            </div>
          )}
          {previousPin && !saved && (
            <div className="space-y-1 text-xs">
              <p>
                Ghim trước thuộc địa chỉ cũ. Nếu vị trí cơ sở vẫn như trước, hãy chọn lại ghim và xác nhận.
              </p>
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={disabled}
                onClick={() => selectManually(previousPin)}
              >
                Dùng lại ghim cũ
              </Button>
            </div>
          )}
          <Button
            type="button"
            size="sm"
            variant="outline"
            disabled={
              disabled || !hasSearchableAddress(address) || ["loading", "rate-limited"].includes(status)
            }
            onClick={() => search.update(address, { force: true })}
          >
            Tìm theo địa chỉ
          </Button>
          {!showCoordinateInput && (
            <Button
              type="button"
              size="sm"
              variant="outline"
              disabled={disabled}
              onClick={() => setShowCoordinateInput(true)}
            >
              Nhập tọa độ
            </Button>
          )}
          {showCoordinateInput && (
            <div className="space-y-2">
              <p className="text-xs text-muted-foreground">
                Trên Google Maps, nhấp chuột phải vào đúng vị trí và bấm vào cặp tọa độ để sao chép.
              </p>
              <label className="block space-y-1 text-xs">
                <span>Vĩ độ, kinh độ</span>
                <Input
                  value={coordinateText}
                  placeholder="10.760000, 106.670000"
                  autoComplete="off"
                  disabled={disabled}
                  aria-invalid={coordinateError}
                  onChange={(event) => {
                    setCoordinateText(event.target.value);
                    setCoordinateError(false);
                  }}
                  onKeyDown={(event) => {
                    if (event.key !== "Enter" || event.nativeEvent.isComposing) return;
                    event.preventDefault();
                    applyCoordinates();
                  }}
                />
              </label>
              {coordinateError && (
                <p role="alert" className="text-xs text-destructive">
                  Dán tọa độ theo dạng vĩ độ, kinh độ. Vĩ độ từ −90 đến 90, kinh độ từ −180 đến 180.
                </p>
              )}
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={disabled || !coordinateText.trim()}
                onClick={applyCoordinates}
              >
                Đặt ghim
              </Button>
            </div>
          )}
          <p className="text-xs text-muted-foreground">
            Địa chỉ được gửi tới Mapbox và có thể được tra cứu thêm qua Photon.
          </p>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="outline" onClick={() => setOpen(false)}>
              Hủy
            </Button>
            <Button type="button" disabled={disabled || !position} onClick={confirm}>
              Xác nhận vị trí
            </Button>
          </div>
        </section>
      )}
    </div>
  );
}
