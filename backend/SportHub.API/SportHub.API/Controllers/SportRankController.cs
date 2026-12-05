using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Services.Interfaces;
using SportHub.API.DTOs.Rank;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api/user-sport-ranks")]
[Authorize]
public class UserSportRankController : ControllerBase
{
    private readonly IUserSportRankService _userSportRankService;
    private readonly ICurrentUserService _currentUserService;

    public UserSportRankController(
        IUserSportRankService userSportRankService,
        ICurrentUserService currentUserService)
    {
        _userSportRankService = userSportRankService;
        _currentUserService = currentUserService;
    }

    [Authorize(Policy = Permissions.ViewUsers)]
    [HttpGet("admin")]
    public async Task<IActionResult> AdminRanks([FromServices] AppDbContext db, [FromQuery] int sportId,
        [FromQuery] RankTier? tier, [FromQuery] string? search, [FromQuery] int page = 1,
        CancellationToken token = default)
    {
        if (sportId <= 0 || page is < 1 or > 100000 || search?.Length > 150 || (tier.HasValue && !Enum.IsDefined(tier.Value)))
            return BadRequest();
        const int pageSize = 25;
        var ranks = db.UserSportRanks.AsNoTracking().Where(rank => rank.SportId == sportId);
        if (tier.HasValue) ranks = ranks.Where(rank => rank.RankTier == tier.Value);
        var keyword = search?.Trim();
        if (!string.IsNullOrEmpty(keyword)) ranks = ranks.Where(rank => rank.User!.Username.Contains(keyword) ||
            rank.User!.Email.Contains(keyword) || (rank.User!.Profile!.FullName ?? "").Contains(keyword));
        var totalItems = await ranks.CountAsync(token);
        var items = await ranks.OrderByDescending(rank => rank.RatingPoints).ThenBy(rank => rank.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(rank => new { rank.Id, rank.User!.Username, rank.User!.Email, rank.User!.Profile!.FullName,
                rank.User!.Profile!.AvatarUrl, SportName = rank.Sport!.Name, rank.RankTier, rank.RatingPoints,
                rank.RankedMatches, rank.Wins, rank.Losses, rank.Draws }).ToListAsync(token);
        return Ok(new { items = items.Select(rank => new { rank.Id, rank.Username, rank.Email, rank.FullName,
            rank.AvatarUrl, rank.SportName, RankTier = rank.RankTier.ToString(), rank.RatingPoints,
            rank.RankedMatches, rank.Wins, rank.Losses, rank.Draws }), totalItems, page, pageSize });
    }

    // GET /api/user-sport-ranks/me
    [HttpGet("me")]
    public async Task<ActionResult<List<UserSportRankDto>>> GetMyRanks()
    {
        var userId = _currentUserService.UserId;
        return Ok(await _userSportRankService.GetByUserIdAsync(userId));
    }

    // GET /api/user-sport-ranks/me/3
    [HttpGet("me/{sportId:int}")]
    public async Task<ActionResult<UserSportRankDto>> GetMyRank(
        int sportId)
    {
        var userId = _currentUserService.UserId;

        var rank = await _userSportRankService.GetByUserAndSportAsync(
            userId, sportId);

        if (rank is null)
            return NotFound(new
            {
                message = "Rank for this sport was not found."
            });

        return Ok(rank);
    }

    // GET /api/user-sport-ranks/users/10
    [HttpGet("users/{userId:int}")]
    [AllowAnonymous]
    public async Task<ActionResult<List<UserSportRankDto>>> GetUserRanks(
        int userId)
    {
        return Ok(await _userSportRankService.GetByUserIdAsync(userId));
    }

    // GET /api/user-sport-ranks/users/10/sports/3
    [HttpGet("users/{userId:int}/sports/{sportId:int}")]
    [AllowAnonymous]
    public async Task<ActionResult<UserSportRankDto>> GetUserRank(
        int userId,
        int sportId)
    {
        var rank = await _userSportRankService.GetByUserAndSportAsync(
            userId, sportId);

        if (rank is null)
            return NotFound(new
            {
                message = "Rank for this user and sport was not found."
            });

        return Ok(rank);
    }

    // GET /api/user-sport-ranks/sports/3/leaderboard
    [HttpGet("sports/{sportId:int}/leaderboard")]
    [AllowAnonymous]
    public async Task<ActionResult<List<UserSportRankDto>>> GetLeaderboard(
        int sportId)
    {
        var ranks = await _userSportRankService.GetBySportIdAsync(sportId);

        var leaderboard = ranks
            .OrderByDescending(rank => rank.RatingPoints)
            .ThenBy(rank => rank.UpdatedAt)
            .ToList();

        return Ok(leaderboard);
    }

    // POST /api/user-sport-ranks/me/sports/3
    [HttpPost("me/sports/{sportId:int}")]
    public async Task<ActionResult<UserSportRankDto>> CreateMyRank(
        int sportId)
    {
        var userId = _currentUserService.UserId;

        var existingRank = await _userSportRankService.GetByUserAndSportAsync(
            userId, sportId);

        if (existingRank is not null)
        {
            return Conflict(new
            {
                message = "You already have a rank for this sport."
            });
        }

        var createdByRequest=await _userSportRankService.CreateUserSportRankAsync(userId, sportId);

        var createdRank = await _userSportRankService.GetByUserAndSportAsync(
            userId, sportId);

        if (createdRank is null)
        {
            return Problem(
                "The rank was created but could not be retrieved.");
        }

        // Creation provenance for callers; response body/status stay backward-compatible.
        Response.Headers["X-SportHub-Rank-Created"]=createdByRequest?"true":"false";
        return CreatedAtAction(
            nameof(GetMyRank),
            new { sportId },
            createdRank);
    }
}
