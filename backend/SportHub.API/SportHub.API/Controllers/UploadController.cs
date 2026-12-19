using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api/upload")]
public class UploadController(
    IImageStorageService imageStorageService,
    IAuthorizationService authorization) : ControllerBase
{
    [Authorize]
    [HttpPost("image")]
    [HttpPost("")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadImage(IFormFile file, [FromQuery] string folder = "venues")
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new { message = "Vui lòng chọn file ảnh để tải lên." });
        }

        folder = folder.ToLowerInvariant();
        if (folder is not ("venues" or "courts"))
        {
            return BadRequest(new { message = "Thư mục ảnh không hợp lệ." });
        }
        var policy = folder == "venues" ? Permissions.UpdateOwnVenue : Permissions.ManageOwnCourts;
        if (!(await authorization.AuthorizeAsync(User, policy)).Succeeded &&
            !(folder == "venues" && (await authorization.AuthorizeAsync(User, Permissions.CreateVenue)).Succeeded))
        {
            return Forbid();
        }
        try
        {
            var url = await imageStorageService.UploadAsync(file, folder);
            return Ok(new { url });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = "Lỗi khi lưu ảnh lên máy chủ: " + ex.Message });
        }
    }
}
