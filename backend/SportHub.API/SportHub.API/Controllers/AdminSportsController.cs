using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Sport;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers
{
    [ApiController]
    [Route("api/admin/sports")]
    public class AdminSportsController : ControllerBase
    {
        private readonly ISportService _sportService;

        public AdminSportsController(
            ISportService sportService)
        {
            _sportService = sportService;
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
    }
}