using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api/upload")]
[Route("api/[controller]")]
public class UploadController(IImageStorageService imageStorageService) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("image")]
    [HttpPost("")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadImage(IFormFile file, [FromQuery] string folder = "venues")
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new { message = "Vui lòng chọn file ảnh để tải lên." });
        }

        try
        {
            var allowedFolders = new[] { "venues", "courts", "sports", "tournaments", "avatars" };
            if (!allowedFolders.Contains(folder.ToLowerInvariant()))
            {
                folder = "venues";
            }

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
