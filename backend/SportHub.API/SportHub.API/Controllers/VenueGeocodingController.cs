using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api/owner/venues/geocode")]
[Authorize(Policy = Permissions.ViewVenues)]
public sealed class VenueGeocodingController(IVenueGeocoder geocoder) : ControllerBase
{
    [HttpPost]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Search(VenueGeocodeRequest request, CancellationToken cancellationToken)
    {
        if (!VenueAccess.UserId(User).HasValue || !VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER"))
        {
            return Forbid();
        }
        try
        {
            return Ok(new VenueGeocodeResponse(await geocoder.SearchAsync(request, cancellationToken)));
        }
        catch (VenueGeocoderBusyException error)
        {
            Response.Headers.RetryAfter = error.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return StatusCode(429, new
            {
                source = error.SourceCode,
                retryAfterSeconds = error.RetryAfterSeconds,
                message = "Dịch vụ tìm địa chỉ đang bận. Bạn vẫn có thể chọn vị trí trên bản đồ."
            });
        }
        catch (Exception error) when (error is HttpRequestException or JsonException
            || error is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return StatusCode(503, new
            {
                message = "Không thể tìm địa chỉ lúc này. Bạn vẫn có thể chọn vị trí trên bản đồ."
            });
        }
    }
}
