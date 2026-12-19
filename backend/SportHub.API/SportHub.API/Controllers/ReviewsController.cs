using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed class CreatePrivateReviewRequest
{
    [Range(1, 5)]
    public int Rating { get; set; }
    [MaxLength(Review.MaxCommentLength)]
    public string? Comment { get; set; }
    public DateTime? ExpectedUpdatedAtUtc { get; set; }
}

[ApiController]
[Authorize]
[Route("api")]
public sealed class ReviewsController(PrivateBookingReviewService reviews) : ControllerBase
{
    [HttpGet("reviews/mine")]
    public Task<IActionResult> Mine(
        int skip = 0,
        int take = 50) =>
        Execute(async userId => await reviews.ListReviewsAsync(
        userId,
        skip,
        take));

    [HttpGet("bookings/{bookingId:int}/review")]
    public Task<IActionResult> Get(int bookingId) =>
        Execute(async userId =>
        (await reviews.GetBookingAsync(userId, bookingId)).Review ?? throw new BookingRequestException(404, "Booking chua co danh gia."));

    [Authorize(Policy = Permissions.CreateReview)]
    [HttpPost("bookings/{bookingId:int}/review")]
    public Task<IActionResult> Create(int bookingId, CreatePrivateReviewRequest request) => Execute(
        async userId => await reviews.CreateAsync(userId, bookingId, request.Rating, request.Comment), 201);

    [Authorize(Policy = Permissions.CreateReview)]
    [HttpPut("bookings/{bookingId:int}/review")]
    public Task<IActionResult> Update(int bookingId, CreatePrivateReviewRequest request) =>
        Execute(
        async userId => await reviews.UpdateAsync(
            userId,
            bookingId,
            request.Rating,
            request.Comment,
            request.ExpectedUpdatedAtUtc));

    private async Task<IActionResult> Execute(Func<int, Task<object>> operation, int status = 200)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            return Forbid();
        }
        try
        {
            return StatusCode(status, await operation(userId.Value));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message
            });
        }
    }
}

