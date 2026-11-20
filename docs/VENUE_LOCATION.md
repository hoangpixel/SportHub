# Venue location selection

The location panel sits directly below the street-address field. Coordinates are optional. Clicking or dragging changes only a local draft. Cancel preserves the draft for reopening; Confirm copies it into the form and closes only the panel. Only the venue Create/Update action persists coordinates.

Default picker view: Vietnam `[16.0583, 108.2772]`, zoom 6. Existing coordinates use zoom 15. Coordinate labels use seven decimal places.

Address searches require a street, a city, and a ward or district and are debounced by 650ms. Saved coordinates and previous results are not replaced by typing: a suggestion requires explicit selection to replace an existing marker. Manual selection cancels in-flight requests and disables automatic search until the administrative area, house number, or at least three street-name characters change. Explicit Search remains available.

## Geocoding proxy

- `POST /api/owner/venues/geocode`: Owner/Admin with the existing ViewVenues policy; no venue writes.
- Uses Photon, an OpenStreetMap-data geocoder supporting search-as-you-type. Public Nominatim is not used because its policy forbids autocomplete.
- Configure a Photon-compatible server with `VenueGeocoding:BaseUrl` or environment variable `VenueGeocoding__BaseUrl`. Default: `https://photon.komoot.io`. Do not configure a Nominatim URL here.
- Timeout: 8 seconds. One outbound request per 1.1 seconds per API process; excess requests return 429 and Retry-After. Success cache: 24 hours; empty-result cache: 10 minutes; maximum 1000 entries. Failures are not cached.
- The public Photon demo has no availability guarantee. For production/high traffic or multiple API replicas, use a private/managed Photon-compatible service and shared throttling, not multiplied demo-server traffic.
- Only the composed venue address is sent upstream. Do not enter confidential addresses. No API keys or user credentials are forwarded.
- Lookup/tile failures keep the marker. Manual selection and saving without a location remain possible.

Existing nullable latitude/longitude columns and DTO validation are reused. No migration is needed. Restart the API to load the new proxy.
