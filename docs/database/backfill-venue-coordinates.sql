SET @venue_id = NULL;
SET @expected_name = NULL;
SET @expected_address = NULL;
SET @verified_latitude = NULL;
SET @verified_longitude = NULL;

START TRANSACTION;

SELECT id, name, address, city, district, ward, latitude, longitude
FROM venues WHERE id = @venue_id FOR UPDATE;

UPDATE venues
SET latitude = @verified_latitude, longitude = @verified_longitude, updated_at = UTC_TIMESTAMP()
WHERE id = @venue_id
  AND BINARY name = BINARY @expected_name
  AND BINARY address = BINARY @expected_address
  AND @verified_latitude BETWEEN -90 AND 90
  AND @verified_longitude BETWEEN -180 AND 180
  AND (latitude IS NULL OR longitude IS NULL
    OR latitude NOT BETWEEN -90 AND 90 OR longitude NOT BETWEEN -180 AND 180);

SELECT ROW_COUNT() AS updated_venues;
SELECT id, name, address, latitude, longitude FROM venues WHERE id = @venue_id;

ROLLBACK;
