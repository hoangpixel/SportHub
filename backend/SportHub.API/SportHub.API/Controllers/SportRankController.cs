using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Services.Interfaces;
using SportHub.API.DTOs.Rank;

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
        {
            return NotFound(new
            {
                message = "Rank for this sport was not found."
            });
        }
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
        {
            return NotFound(new
            {
                message = "Rank for this user and sport was not found."
            });
        }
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

        var createdByRequest = await _userSportRankService.CreateUserSportRankAsync(userId, sportId);

        var createdRank = await _userSportRankService.GetByUserAndSportAsync(
            userId, sportId);

        if (createdRank is null)
        {
            return Problem(
                "The rank was created but could not be retrieved.");
        }

        // Creation provenance for callers; response body/status stay backward-compatible.
        Response.Headers["X-SportHub-Rank-Created"] = createdByRequest ? "true" : "false";
        return CreatedAtAction(
            nameof(GetMyRank),
            new { sportId },
            createdRank);
    }
}
