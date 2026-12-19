import { Component, useEffect, useMemo, useRef, useState } from 'react';
import { Search, X, MapPin, ChevronDown, Check, LoaderCircle, LocateFixed } from 'lucide-react';
import { VenueExplorerMap } from './venue-explorer-map';
import { publicVenueAreas, publicVenueMapData, searchPublicVenues } from '@/services/public-venue-map.mjs';
import { distanceInKm, formatDistance, venuePosition } from '@/services/venue-map.mjs';
import './venue-explorer-map.css';

class PublicMapBoundary extends Component {
  state = { failed: false };
  static getDerivedStateFromError() {
    return { failed: true };
  }
  render() {
    return this.state.failed ? (
      <p role="alert" className="venue-map-empty">
        Không mở được bản đồ. Bạn vẫn có thể xem danh sách cơ sở bên dưới.
      </p>
    ) : (
      this.props.children
    );
  }
}

export function VenueAreaMap({
  venues,
  loading = false,
  error = "",
  area,
  nearby = false,
  onNearbyChange,
  onUserPositionChange,
}) {
  const sourceKey = JSON.stringify([area?.city, area?.district, area?.ward]);
  const [override, setOverride] = useState(null);
  const selected = override?.sourceKey === sourceKey ? override.area : area || {};
  const [query, setQuery] = useState("");
  const [panel, setPanel] = useState(null);
  const [focused, setFocused] = useState(null);
  const [fitRequest, setFitRequest] = useState(0);
  const [userPosition, setUserPosition] = useState(null);
  const [userAccuracy, setUserAccuracy] = useState(null);
  const [locationStatus, setLocationStatus] = useState("idle");
  const request = useRef(0);
  const locationRequest = useRef(0);
  const input = useRef(null);
  const areas = useMemo(() => publicVenueAreas(venues), [venues]);
  const areaData = useMemo(
    () => publicVenueMapData(venues, selected),
    [venues, selected.city, selected.district, selected.ward]
  );
  const results = useMemo(() => searchPublicVenues(areaData.venues, query), [areaData.venues, query]);
  const data = useMemo(() => {
    const withDistance = results.map((venue) => {
      const distance = userPosition ? distanceInKm(userPosition, venuePosition(venue)) : null;
      return { ...venue, distanceKm: distance, distanceLabel: formatDistance(distance) };
    });
    return publicVenueMapData(withDistance);
  }, [results, userPosition]);
  const areaLabel =
    [selected.ward, selected.district, selected.city].find((value) => value && value !== "all") ||
    "Tất cả khu vực";
  const chooseArea = (next) => {
    setOverride({ sourceKey, area: next });
    setQuery("");
    setFocused(null);
    setPanel(null);
    setFitRequest((value) => value + 1);
  };
  const chooseVenue = (venue) => {
    if (!venuePosition(venue)) return;
    setFocused({ id: venue.id, request: ++request.current });
    setPanel(null);
  };
  const locateUser = () => {
    if (!navigator.geolocation) {
      setLocationStatus("unsupported");
      return;
    }
    const current = ++locationRequest.current;
    setLocationStatus("loading");
    navigator.geolocation.getCurrentPosition(
      ({ coords }) => {
        if (current !== locationRequest.current) return;
        const position = [coords.latitude, coords.longitude];
        setUserPosition(position);
        setUserAccuracy(Number.isFinite(coords.accuracy) ? coords.accuracy : null);
        setLocationStatus("ready");
        onNearbyChange?.(true);
        onUserPositionChange?.(position);
        setFocused(null);
        setPanel(null);
      },
      () => {
        if (current === locationRequest.current) setLocationStatus("denied");
      },
      { enableHighAccuracy: true, timeout: 10000, maximumAge: 300000 }
    );
  };
  useEffect(() => {
    if (nearby && !userPosition && locationStatus === "idle") locateUser();
    if (!nearby) {
      locationRequest.current++;
      setUserPosition(null);
      setUserAccuracy(null);
      setLocationStatus("idle");
    }
  }, [nearby]);
  useEffect(
    () => () => {
      locationRequest.current++;
    },
    []
  );
  const nearestDistance = useMemo(
    () =>
      data.venues.reduce((nearest, venue) => {
        if (!Number.isFinite(venue.distanceKm)) return nearest;
        return nearest == null || venue.distanceKm < nearest ? venue.distanceKm : nearest;
      }, null),
    [data.venues]
  );
  return (
    <section aria-label="Khám phá sân theo khu vực" className="space-y-4">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div>
          <h2 className="text-xl sm:text-2xl font-extrabold tracking-tight">
            Khám phá sân theo khu vực sôi động
          </h2>
          <p className="text-xs text-muted-foreground mt-1">Chọn nơi chơi, tìm trận đấu tiếp theo.</p>
        </div>
        <span className="text-[10px] font-semibold uppercase tracking-widest text-primary">
          Bản đồ cơ sở SportHub
        </span>
      </div>
      <div
        className="venue-explorer"
        onKeyDown={(event) => {
          if (event.key === "Escape") setPanel(null);
        }}
      >
        {!loading && !error && (
          <PublicMapBoundary>
            <VenueExplorerMap
              markers={data.markers}
              venues={data.venues}
              focused={focused}
              fitRequest={fitRequest}
              userPosition={userPosition}
              userAccuracy={userAccuracy}
              onClusterZoom={() => setPanel(null)}
              onFit={() => {
                setFocused(null);
                setFitRequest((value) => value + 1);
                setPanel(null);
              }}
            />
          </PublicMapBoundary>
        )}
        <div className="venue-map-top">
          <form
            role="search"
            className="venue-map-search"
            onSubmit={(event) => {
              event.preventDefault();
              const first = results.find(venuePosition);
              if (first) chooseVenue(first);
            }}
          >
            <Search size={19} aria-hidden="true" />
            <input
              ref={input}
              aria-label="Tìm cơ sở theo tên, địa chỉ hoặc quận"
              placeholder="Tìm cơ sở, địa chỉ, quận..."
              value={query}
              disabled={loading || Boolean(error)}
              onFocus={() => {
                if (query) setPanel("search");
              }}
              onChange={(event) => {
                setQuery(event.target.value);
                setPanel(event.target.value ? "search" : null);
                setFocused(null);
              }}
              aria-controls={panel === "search" ? "venue-map-results" : undefined}
            />
            {query && (
              <button
                type="button"
                aria-label="Xóa tìm kiếm"
                className="venue-map-icon-button"
                onClick={() => {
                  setQuery("");
                  setFocused(null);
                  setPanel(null);
                  input.current?.focus();
                }}
              >
                <X size={16} />
              </button>
            )}
          </form>
          <button
            type="button"
            className="venue-map-chip"
            aria-expanded={panel === "areas"}
            aria-controls="venue-map-areas"
            disabled={loading || Boolean(error)}
            onClick={() => setPanel((current) => (current === "areas" ? null : "areas"))}
          >
            <MapPin size={14} aria-hidden="true" />
            <span>{areaLabel}</span>
            <ChevronDown size={13} aria-hidden="true" />
          </button>
          {panel === "areas" && (
            <div id="venue-map-areas" className="venue-map-areas" aria-label="Lọc khu vực">
              <button
                type="button"
                aria-pressed={areaLabel === "Tất cả khu vực"}
                onClick={() => chooseArea({})}
              >
                <span>Tất cả khu vực</span>
                <Check size={14} aria-hidden="true" />
              </button>
              {areas.map((item) => (
                <button
                  key={item.key}
                  type="button"
                  aria-pressed={selected.city === item.city && selected.district === item.district}
                  onClick={() => chooseArea({ city: item.city, district: item.district })}
                >
                  <span>
                    {item.district}
                    <small>{item.city}</small>
                  </span>
                  <span>{item.count} cơ sở</span>
                </button>
              ))}
              {areas.length === 0 && (
                <p className="p-3 text-xs text-muted-foreground">Chưa có khu vực để lọc.</p>
              )}
            </div>
          )}
          <button
            type="button"
            className={`venue-map-chip venue-map-nearby ${locationStatus === "ready" ? "venue-map-nearby--active" : ""}`}
            onClick={locateUser}
            disabled={loading || Boolean(error) || locationStatus === "loading"}
          >
            {locationStatus === "loading" ? (
              <LoaderCircle size={14} className="animate-spin" aria-hidden="true" />
            ) : (
              <LocateFixed size={14} aria-hidden="true" />
            )}
            <span>{locationStatus === "ready" ? "Đã định vị bạn" : "Gần bạn"}</span>
          </button>
          {locationStatus === "denied" && (
            <p role="alert" className="venue-map-location-message">
              Hãy cho phép trình duyệt truy cập vị trí để tìm sân gần bạn.
            </p>
          )}
          {locationStatus === "unsupported" && (
            <p role="alert" className="venue-map-location-message">
              Trình duyệt này không hỗ trợ định vị.
            </p>
          )}
          {panel === "search" && query && (
            <div id="venue-map-results" className="venue-map-areas" aria-label="Kết quả tìm cơ sở">
              {results.length === 0 ? (
                <p className="p-3 text-xs text-muted-foreground">Không tìm thấy cơ sở phù hợp.</p>
              ) : (
                results.map((venue) => (
                  <button
                    key={venue.id}
                    type="button"
                    disabled={!venuePosition(venue)}
                    onClick={() => chooseVenue(venue)}
                  >
                    <span>
                      {venue.name}
                      <small>{venue.address || venue.district}</small>
                    </span>
                    <span>
                      {venuePosition(venue) ? <MapPin size={15} aria-hidden="true" /> : "Chưa có vị trí"}
                    </span>
                  </button>
                ))
              )}
            </div>
          )}
        </div>
        {loading ? (
          <div role="status" className="venue-map-empty">
            <LoaderCircle className="animate-spin" size={24} />
            Đang tải cơ sở trên bản đồ...
          </div>
        ) : error ? (
          <div role="alert" className="venue-map-empty">
            <strong>Không tải được cơ sở</strong>
            <p>{error}</p>
          </div>
        ) : (
          <>
            {data.markers.length === 0 && (
              <div role="status" className="venue-map-empty">
                <MapPin size={25} />
                <strong>{data.venues.length ? "Cơ sở chưa có vị trí" : "Chưa tìm thấy cơ sở"}</strong>
                <p>
                  {data.venues.length
                    ? "Các cơ sở này chưa có tọa độ hợp lệ để hiển thị."
                    : "Thử tìm tên khác hoặc chọn Tất cả khu vực."}
                </p>
              </div>
            )}
            <div role="status" aria-live="polite" className="venue-map-summary">
              <strong>{data.markers.length}</strong> cơ sở có vị trí · {data.missingCoordinates} chưa có tọa
              độ hợp lệ
              {nearestDistance != null && (
                <>
                  {" · Gần nhất "}
                  <strong>{formatDistance(nearestDistance)}</strong>
                </>
              )}
            </div>
          </>
        )}
      </div>
    </section>
  );
}
