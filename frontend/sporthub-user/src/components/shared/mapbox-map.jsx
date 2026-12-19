import { createContext, useContext, useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import mapboxgl from 'mapbox-gl';
import 'mapbox-gl/dist/mapbox-gl.css';
import { MAPBOX_TOKEN, MAPBOX_STYLE, MAPBOX_DARK_STYLE } from '@/services/mapbox.mjs';
import './mapbox-map.css';
import { VIETNAM_CENTER } from '@/services/venue-map.mjs';

const MapContext = createContext(null);
export const useMapbox = () => useContext(MapContext);
export const lngLat = (position) => [position[1], position[0]];
export function fitMap(map, markers, zoom = 6) {
  if (!markers.length) map.jumpTo({ center: lngLat(VIETNAM_CENTER), zoom });
  else if (markers.length === 1) map.jumpTo({ center: lngLat(markers[0].position), zoom: 15 });
  else {
    const bounds = new mapboxgl.LngLatBounds();
    markers.forEach((marker) => bounds.extend(lngLat(marker.position)));
    map.fitBounds(bounds, {
      padding: { top: 125, bottom: 60, left: 40, right: 65 },
      maxZoom: 15,
      duration: 0,
    });
  }
}
export function MapboxMap({ children, className = '', label, scrollZoom = true }) {
  const container = useRef(null);
  const [map, setMap] = useState(null);
  const [status, setStatus] = useState('loading');
  useEffect(() => {
    if (!MAPBOX_TOKEN) {
      setStatus('missing');
      return;
    }
    let instance;
    let observer;
    let themeObserver;
    try {
      const root = document.documentElement;
      let dark = root.classList.contains('dark');
      instance = new mapboxgl.Map({
        container: container.current,
        accessToken: MAPBOX_TOKEN,
        style: 'mapbox://styles/' + (dark ? MAPBOX_DARK_STYLE : MAPBOX_STYLE),
        center: lngLat(VIETNAM_CENTER),
        zoom: 6,
        scrollZoom,
        language: 'vi',
        attributionControl: true,
      });
      instance.addControl(new mapboxgl.NavigationControl({ showCompass: false }), 'bottom-right');
      instance.on('load', () => {
        setStatus('ready');
        setMap(instance);
      });
      instance.on('error', () => setStatus('error'));
      instance.on('idle', () => setStatus('ready'));
      observer = new ResizeObserver(() => instance.resize());
      observer.observe(container.current);
      themeObserver = new MutationObserver(() => {
        const nextDark = root.classList.contains('dark');
        if (nextDark === dark) return;
        dark = nextDark;
        setStatus('loading');
        instance.setStyle('mapbox://styles/' + (dark ? MAPBOX_DARK_STYLE : MAPBOX_STYLE));
      });
      themeObserver.observe(root, { attributes: true, attributeFilter: ['class'] });
    } catch {
      setStatus('error');
    }
    return () => {
      themeObserver?.disconnect();
      observer?.disconnect();
      instance?.remove();
    };
  }, [scrollZoom]);
  return (
    <div className={'sporthub-map relative h-full w-full ' + className} aria-label={label}>
      <div ref={container} className="h-full w-full" />
      {map && <MapContext.Provider value={map}>{children}</MapContext.Provider>}
      {status !== 'ready' && (
        <p
          role={status === 'loading' ? 'status' : 'alert'}
          className={
            status === 'loading'
              ? 'sr-only'
              : 'absolute left-3 right-12 top-32 z-10 w-fit max-w-[calc(100%-4rem)] rounded border border-border bg-background/95 p-2 text-xs text-foreground shadow-sm'
          }
        >
          {status === 'missing'
            ? 'Chưa cấu hình token Mapbox.'
            : status === 'error'
              ? 'Không tải được bản đồ Mapbox. Kiểm tra kết nối và token.'
              : 'Đang tải bản đồ Mapbox…'}
        </p>
      )}
    </div>
  );
}
export function MapboxMarker({
  position,
  children,
  label,
  onMove,
  onClick,
  draggable = false,
  focused = false,
  focusRequest,
  count = 1,
}) {
  const map = useMapbox();
  const callback = useRef(onMove);
  callback.current = onMove;
  const [popupElement] = useState(() => document.createElement('div'));
  const [markerElement] = useState(() => {
    const element = document.createElement('button');
    element.type = 'button';
    element.className = 'sporthub-map-marker';
    element.style.cssText =
      'width:28px;height:28px;border-radius:50%;background:#059669;border:3px solid white;color:white;box-shadow:0 2px 8px #0005;font-weight:700';
    return element;
  });
  const marker = useRef(null);
  const popup = useRef(null);
  const latitude = position[0],
    longitude = position[1];
  useEffect(() => {
    if (!onClick) return;
    markerElement.addEventListener('click', onClick);
    return () => markerElement.removeEventListener('click', onClick);
  }, [markerElement, onClick]);
  useEffect(() => {
    popup.current = new mapboxgl.Popup({
      anchor: 'bottom',
      offset: 16,
      maxWidth: '300px',
      className: 'venue-place-popup',
    }).setDOMContent(popupElement);
    marker.current = new mapboxgl.Marker({ element: markerElement, draggable })
      .setLngLat([longitude, latitude])
      .addTo(map);
    let adjustingPopup = false;
    let popupFrame;
    const keepPopupVisible = () => {
      if (adjustingPopup || map.isMoving() || !popup.current.isOpen()) return;
      const viewport = map.getContainer().getBoundingClientRect();
      const explorer = map.getContainer().closest('.venue-explorer');
      const toolbar = explorer?.querySelector('.venue-map-top')?.getBoundingClientRect();
      const overview = explorer?.querySelector('.venue-map-fit')?.getBoundingClientRect();
      const margin = 12;
      const top =
        Math.max(viewport.top, toolbar?.bottom ?? viewport.top, overview?.bottom ?? viewport.top) + margin;
      const bottom = viewport.bottom - margin;
      if (explorer) {
        // Leave room for the popup tip, the marker and its offset.
        popupElement.style.maxHeight = `${Math.max(80, Math.floor(bottom - top - 40))}px`;
      }
      const card = popup.current.getElement().getBoundingClientRect();
      const x =
        Math.max(0, card.right - viewport.right + margin) - Math.max(0, viewport.left + margin - card.left);
      const y = Math.max(0, card.bottom - bottom) - Math.max(0, top - card.top);
      if (Math.abs(x) > 1 || Math.abs(y) > 1) {
        adjustingPopup = true;
        map.panBy([x, y], { duration: 0 });
        adjustingPopup = false;
      }
    };
    const schedulePopupFit = () => {
      if (adjustingPopup || !popup.current.isOpen()) return;
      window.cancelAnimationFrame(popupFrame);
      popupFrame = window.requestAnimationFrame(keepPopupVisible);
    };
    let popupObserver;
    if (children) {
      marker.current.setPopup(popup.current);
      popup.current.on('open', schedulePopupFit);
      map.on('moveend', schedulePopupFit);
      map.on('resize', schedulePopupFit);
      popupObserver = new ResizeObserver(schedulePopupFit);
      popupObserver.observe(popupElement);
    }
    const drag = () => {
      const location = marker.current.getLngLat().wrap();
      callback.current?.({ latitude: location.lat, longitude: location.lng });
    };
    marker.current.on('dragend', drag);
    return () => {
      if (children) {
        map.off('moveend', schedulePopupFit);
        map.off('resize', schedulePopupFit);
        popupObserver.disconnect();
        window.cancelAnimationFrame(popupFrame);
      }
      marker.current.remove();
      popup.current.remove();
    };
  }, [map, draggable, popupElement, markerElement]);
  useEffect(() => {
    marker.current?.setLngLat([longitude, latitude]);
  }, [latitude, longitude]);
  useEffect(() => {
    markerElement.setAttribute('aria-label', label);
    markerElement.title = label;
    markerElement.textContent = count > 1 ? String(count) : '●';
  }, [label, markerElement, count]);
  useEffect(() => {
    if (focused && popup.current && !popup.current.isOpen()) marker.current?.togglePopup();
  }, [focused, focusRequest]);
  return children ? createPortal(children, popupElement) : null;
}

export function MapboxUserMarker({ position, accuracy }) {
  const map = useMapbox();
  const marker = useRef(null);
  useEffect(() => {
    if (!position) return undefined;
    const element = document.createElement('div');
    element.className = 'sporthub-map-user-marker';
    element.setAttribute('aria-label', 'Vị trí của bạn');
    if (Number.isFinite(accuracy))
      element.title = `Vị trí hiện tại, độ chính xác khoảng ${Math.round(accuracy)} m`;
    marker.current = new mapboxgl.Marker({ element }).setLngLat(lngLat(position)).addTo(map);
    return () => {
      marker.current?.remove();
      marker.current = null;
    };
  }, [map, position]);
  useEffect(() => {
    if (position) marker.current?.setLngLat(lngLat(position));
  }, [position]);
  return null;
}
