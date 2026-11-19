import { useEffect } from 'react';
import { tooltip, DomUtil } from 'leaflet';
import { useMap } from 'react-leaflet';
import './venue-map-labels.css';

const archipelagoLabels = [
  { name: 'Quần đảo Hoàng Sa', position: [16.5, 112] },
  { name: 'Quần đảo Trường Sa', position: [9.5, 114.5] },
];

export function VenueMapLabels() {
  const map = useMap();

  useEffect(() => {
    const labels = archipelagoLabels.map(({ name, position }) => {
      const content = DomUtil.create('span');
      content.textContent = name;
      const country = DomUtil.create('small', '', content);
      country.textContent = 'Việt Nam';
      return tooltip({ permanent: true, direction: 'center', opacity: 1,
        interactive: false, className: 'venue-archipelago-label' })
        .setLatLng(position).setContent(content);
    });

    const update = () => {
      const visible = map.getZoom() >= 4 && map.getZoom() <= 9;
      labels.forEach(label => {
        if (visible && !map.hasLayer(label)) label.addTo(map);
        else if (!visible && map.hasLayer(label)) map.removeLayer(label);
      });
    };
    update();
    map.on('zoomend', update);
    return () => {
      map.off('zoomend', update);
      labels.forEach(label => { if (map.hasLayer(label)) map.removeLayer(label); });
    };
  }, [map]);

  return null;
}
