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
    public async Task<IActionResult> Search(VenueGeocodeRequest request, CancellationToken cancellationToken)
    {
        if (!VenueAccess.UserId(User).HasValue || !VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER")) return Forbid();
        try { return Ok(new VenueGeocodeResponse(await geocoder.SearchAsync(request.Query, cancellationToken, request.Ward))); }
        catch (VenueGeocoderBusyException)
        {
            Response.Headers.RetryAfter = "2";
            return StatusCode(429, new { message = "Dịch vụ tìm địa chỉ đang bận. Vui lòng thử lại sau vài giây." });
        }
        catch (Exception error) when (error is HttpRequestException or JsonException
            || error is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return StatusCode(503, new { message = "Không thể tìm địa chỉ lúc này. Bạn vẫn có thể chọn vị trí trên bản đồ." });
        }
    }
}
