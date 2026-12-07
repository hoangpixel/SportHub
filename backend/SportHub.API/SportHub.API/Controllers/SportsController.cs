using Microsoft.AspNetCore.Mvc;
using SportHub.API.Services.Interfaces;
using SportHub.API.Helpers;

namespace SportHub.API.Controllers
{
    [ApiController]
    [ServiceFilter(typeof(ApiExceptionFilter))]
    [Route("api/sports")]
    public class SportsController : ControllerBase
    {
        private readonly ISportService _sportService;

        public SportsController(
            ISportService sportService)
        {
            _sportService = sportService;
        }


        // Lấy danh sách môn thể thao
        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] bool activeOnly = false)
        {
            var result =
                await _sportService.GetAllAsync(activeOnly);

            return Ok(result);
        }


        // Lấy chi tiết môn thể thao
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            var result =
                await _sportService.GetByIdAsync(id);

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
    }
}
