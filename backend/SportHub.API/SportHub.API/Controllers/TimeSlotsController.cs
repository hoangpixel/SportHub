using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;

namespace SportHub.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TimeSlotsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public TimeSlotsController(AppDbContext context)
        {
            _context = context;
        }

        // GET: /api/timeslots
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<TimeSlot>>> GetTimeSlots()
        {
            var slots = await _context.TimeSlots
                .Where(t => t.Status == "ACTIVE")
                .OrderBy(t => t.StartTime)
                .ToListAsync();

            return Ok(slots);
        }
    }
}
