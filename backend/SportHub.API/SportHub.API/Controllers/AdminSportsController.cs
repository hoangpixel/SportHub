using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Sport;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers
{
    [ApiController]
    [ServiceFilter(typeof(ApiExceptionFilter))]
    [Route("api/admin/sports")]
    public class AdminSportsController : ControllerBase
    {
        private readonly ISportService _sportService;
        private readonly IImageStorageService _imageStorageService;
        private readonly ILogger<AdminSportsController> _logger;

        public AdminSportsController(
            ISportService sportService,
            IImageStorageService imageStorageService,
            ILogger<AdminSportsController> logger)
        {
            _sportService = sportService;
            _imageStorageService = imageStorageService;
            _logger = logger;
        }

        // Lấy danh sách môn thể thao có phân trang và tìm kiếm cho Admin
        [Authorize(Policy = Permissions.ViewSports)]
        [HttpGet]
        public async Task<IActionResult> GetSports(
            [FromQuery] int page = 1,
            [FromQuery] int size = 10,
            [FromQuery] string? keyword = null,
            [FromQuery] string? status = null)
        {
            if (page < 1)
            {
                return BadRequest(new { message = "Page phải >= 1." });
            }

            if (size < 1 || size > 100)
            {
                return BadRequest(new { message = "Size phải từ 1 đến 100." });
            }

            var result = await _sportService.GetPagedAsync(
                page,
                size,
                keyword,
                status
            );

            return Ok(result);
        }


        // Tạo môn thể thao mới
        [Authorize(Policy = Permissions.CreateSport)]
        [HttpPost]
        public async Task<IActionResult> Create(
            [FromBody] CreateSportRequest request)
        {
            try
            {
                var result =
                    await _sportService.CreateAsync(request);

                return CreatedAtAction(
                    nameof(SportsController.GetById),
                    "Sports",
                    new { id = result.Id },
                    result
                );
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new
                {
                    message = ex.Message
                });
            }
        }


        // Cập nhật môn thể thao
        [Authorize(Policy = Permissions.UpdateSport)]
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(
            int id,
            [FromBody] UpdateSportRequest request)
        {
            try
            {
                var result =
                    await _sportService.UpdateAsync(
                        id,
                        request
                    );

                if (result == null)
                {
                    return NotFound(new
                    {
                        message =
                            "Không tìm thấy môn thể thao."
                    });
                }

                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new
                {
                    message = ex.Message
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new
                {
                    message = ex.Message
                });
            }
        }


        [Authorize(Policy = Permissions.UpdateSport)]
        [HttpPatch("{id:int}/status")]
        public async Task<IActionResult> UpdateStatus(int id, [FromBody] UpdateSportStatusRequest request)
        {
            var result = await _sportService.UpdateStatusAsync(id, request.Status);
            return result is null ? NotFound(new { message = "Không tìm thấy môn thể thao." }) : Ok(result);
        }

        // Xóa môn thể thao
        [Authorize(Policy = Permissions.DeleteSport)]
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            bool deleted =
                await _sportService.DeleteAsync(id);

            if (!deleted)
            {
                return NotFound(new
                {
                    message =
                        "Không tìm thấy môn thể thao."
                });
            }

            return Ok(new
            {
                message =
                    "Xóa môn thể thao thành công."
            });
        }

        // Upload và cập nhật hình ảnh môn thể thao
        [Authorize(Policy = Permissions.UpdateSport)]
        [HttpPut("{id:int}/image")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> UpdateImage(
            int id,
            IFormFile file)
        {
            try
            {
                var sport =
                    await _sportService.GetByIdAsync(id);

                if (sport == null)
                {
                    return NotFound(new
                    {
                        message =
                            "Không tìm thấy môn thể thao."
                    });
                }

                string? oldImage = sport.IconUrl;

                var result = await ImageReplacement.ReplaceAsync(_imageStorageService, file,
                    $"sports/{id}", oldImage,
                    url => _sportService.UpdateImageAsync(id, url), _logger);
                if (result == null)
                {
                    return NotFound(new { message = "Không tìm thấy môn thể thao." });
                }
                return Ok(result);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new
                {
                    message = ex.Message
                });
            }
        }
    }
}
