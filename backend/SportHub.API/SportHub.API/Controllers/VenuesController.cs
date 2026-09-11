using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Helpers;

namespace SportHub.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class VenuesController : ControllerBase
    {
        private readonly AppDbContext _context;

        public VenuesController(AppDbContext context)
        {
            _context = context;
        }

        // GET: /api/venues
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<VenueDto>>> GetVenues([FromQuery] string? city)
        {
            var query = _context.Venues.Where(v => v.Status == "ACTIVE");

            if (!string.IsNullOrWhiteSpace(city))
            {
                query = query.Where(v => v.City != null && v.City.Contains(city));
            }

            var venues = await query
                .OrderBy(v => v.Name)
                .Select(v => new VenueDto
                {
                    Id = v.Id,
                    OwnerId = v.OwnerId,
                    Name = v.Name,
                    Address = v.Address,
                    City = v.City,
                    District = v.District,
                    Description = v.Description,
                    ImageUrl = v.ImageUrl,
                    PhoneNumber = v.PhoneNumber,
                    IsActive = v.Status == "ACTIVE",
                    TotalCourts = v.Courts.Count(c => c.Status != "INACTIVE")
                })
                .ToListAsync();

            return Ok(venues);
        }

        // GET: /api/venues/{id}
        [AllowAnonymous]
        [HttpGet("{id}")]
        public async Task<ActionResult<VenueDto>> GetVenue(int id)
        {
            var venue = await _context.Venues
                .Where(v => v.Id == id && v.Status == "ACTIVE")
                .Select(v => new VenueDto
                {
                    Id = v.Id,
                    OwnerId = v.OwnerId,
                    Name = v.Name,
                    Address = v.Address,
                    City = v.City,
                    District = v.District,
                    Description = v.Description,
                    ImageUrl = v.ImageUrl,
                    PhoneNumber = v.PhoneNumber,
                    IsActive = v.Status == "ACTIVE",
                    TotalCourts = v.Courts.Count(c => c.Status != "INACTIVE")
                })
                .FirstOrDefaultAsync();

            if (venue == null)
            {
                return NotFound(new { message = $"Venue với ID {id} không tồn tại." });
            }

            return Ok(venue);
        }

        // POST: /api/owner/venues
        [Authorize(Policy = Permissions.CreateVenue)]
        [HttpPost("/api/owner/venues")]
        public async Task<ActionResult<VenueDto>> CreateVenue([FromBody] CreateVenueDto dto)
        {
            var ownerId = dto.OwnerId;
            if (ownerId <= 0)
            {
                var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (int.TryParse(userIdClaim, out var parsedId))
                {
                    ownerId = parsedId;
                }
            }

            var venue = new Venue
            {
                OwnerId = ownerId,
                Name = dto.Name,
                Address = dto.Address,
                City = dto.City,
                District = dto.District,
                Description = dto.Description,
                ImageUrl = dto.ImageUrl,
                PhoneNumber = dto.PhoneNumber,
                Status = "ACTIVE",
                CreatedAt = DateTime.Now
            };

            _context.Venues.Add(venue);
            await _context.SaveChangesAsync();

            return CreatedAtAction(nameof(GetVenue), new { id = venue.Id }, new VenueDto
            {
                Id = venue.Id,
                OwnerId = venue.OwnerId,
                Name = venue.Name,
                Address = venue.Address,
                City = venue.City,
                District = venue.District,
                Description = venue.Description,
                ImageUrl = venue.ImageUrl,
                PhoneNumber = venue.PhoneNumber,
                IsActive = true,
                TotalCourts = 0
            });
        }

        // PUT: /api/owner/venues/{id}
        [Authorize(Policy = Permissions.UpdateOwnVenue)]
        [HttpPut("/api/owner/venues/{id}")]
        public async Task<IActionResult> UpdateVenue(int id, [FromBody] UpdateVenueDto dto)
        {
            var venue = await _context.Venues.FirstOrDefaultAsync(v => v.Id == id);
            if (venue == null)
            {
                return NotFound(new { message = $"Venue với ID {id} không tồn tại." });
            }

            venue.Name = dto.Name;
            venue.Address = dto.Address;
            venue.City = dto.City;
            venue.District = dto.District;
            venue.Description = dto.Description;
            venue.ImageUrl = dto.ImageUrl;
            venue.PhoneNumber = dto.PhoneNumber;
            venue.Status = dto.IsActive ? "ACTIVE" : "INACTIVE";
            venue.UpdatedAt = DateTime.Now;

            await _context.SaveChangesAsync();
            return NoContent();
        }

        // GET: /api/owner/venues (Lấy danh sách venues của owner - tự động nhận diện owner qua token nếu không truyền qua query)
        [Authorize(Policy = Permissions.UpdateOwnVenue)]
        [HttpGet("/api/owner/venues")]
        public async Task<ActionResult<IEnumerable<VenueDto>>> GetOwnerVenues([FromQuery] int? ownerId)
        {
            var query = _context.Venues.AsQueryable();

            if (ownerId.HasValue)
            {
                query = query.Where(v => v.OwnerId == ownerId.Value);
            }
            else
            {
                var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (int.TryParse(userIdClaim, out var parsedId))
                {
                    query = query.Where(v => v.OwnerId == parsedId);
                }
            }

            var venues = await query
                .OrderByDescending(v => v.Id)
                .Select(v => new VenueDto
                {
                    Id = v.Id,
                    OwnerId = v.OwnerId,
                    Name = v.Name,
                    Address = v.Address,
                    City = v.City,
                    District = v.District,
                    Description = v.Description,
                    ImageUrl = v.ImageUrl,
                    PhoneNumber = v.PhoneNumber,
                    IsActive = v.Status == "ACTIVE",
                    TotalCourts = v.Courts.Count(c => c.Status != "INACTIVE")
                })
                .ToListAsync();

            return Ok(venues);
        }

        // PUT: /api/owner/venues/{id}/status (Đổi trạng thái Venue ACTIVE / INACTIVE)
        [Authorize(Policy = Permissions.UpdateOwnVenue)]
        [HttpPut("/api/owner/venues/{id}/status")]
        public async Task<IActionResult> ToggleVenueStatus(int id, [FromQuery] bool isActive)
        {
            var venue = await _context.Venues.FirstOrDefaultAsync(v => v.Id == id);
            if (venue == null)
            {
                return NotFound(new { message = $"Venue với ID {id} không tồn tại." });
            }

            venue.Status = isActive ? "ACTIVE" : "INACTIVE";
            venue.UpdatedAt = DateTime.Now;

            await _context.SaveChangesAsync();
            return Ok(new { message = $"Đã cập nhật trạng thái cơ sở thành {(isActive ? "ACTIVE" : "INACTIVE")}." });
        }
    }
}

