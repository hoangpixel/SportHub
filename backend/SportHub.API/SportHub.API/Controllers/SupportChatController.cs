using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs;
using SportHub.API.Services.Interfaces;
using SportHub.API.Helpers;
using SportHub.API.DTOs.Support;
using SportHub.API.Domain.Support;

namespace SportHub.API.Controllers;

[ApiController]
[Authorize]
public class SupportChatController : ControllerBase
{
    private readonly ISupportConversationAdminService _administration;
    private readonly ISupportReadService _reads;
    private readonly ISupportCreationService _creations;
    private readonly ISupportReplyService _replies;

    public SupportChatController(
        ISupportConversationAdminService administration,
        ISupportReadService reads,
        ISupportCreationService creations,
        ISupportReplyService replies)
    {
        _administration = administration;
        _reads = reads;
        _creations = creations;
        _replies = replies;
    }


    // =========================================================
    // CUSTOMER
    // =========================================================

    // POST /api/customer/conversations
    [HttpPost("api/customer/conversations")]
    [ServiceFilter(typeof(SupportExceptionFilter))]
    public async Task<ActionResult<ConversationDto>>
        CreateCustomerConversation([FromBody] CreateSupportConversationRequest request)
    {
        // Legacy response/status retained; validated subject + initialMessage now required.
        var c = await _creations.CreateCustomerAsync(request, HttpContext.RequestAborted);
        return Ok(new ConversationDto
        {
            Id = c.Id,
            CustomerId = c.Customer.Id,
            CustomerName = c.Customer.Username,
            AssignedStaffId = c.AssignedStaff?.Id,
            AssignedStaffName = c.AssignedStaff?.Username,
            Status = SupportStatusContract.ToStored(c.Status, c.AssignedStaff?.Id),
            CreatedAt = c.CreatedAt,
            UpdatedAt = c.UpdatedAt
        });
    }

    // GET /api/customer/conversations
    [HttpGet("api/customer/conversations/my")]
    [ServiceFilter(typeof(SupportExceptionFilter))]
    public async Task<ActionResult<ConversationDto>>
        GetCustomerConversations()
    {
        var conversation = await _reads.LegacyMyAsync(HttpContext.RequestAborted);

        return Ok(conversation);
    }

    // GET /api/customer/conversation/{id}/messages
    [HttpGet("api/customer/conversations/{id}/messages")]
    [ServiceFilter(typeof(SupportExceptionFilter))]
    public async Task<IActionResult> GetMessages(
        int id,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await _reads.LegacyMessagesAsync(id, page, pageSize, HttpContext.RequestAborted);

        return Ok(result);
    }

    // POST /api/customer/conversations/{id}/messages
    [HttpPost("api/customer/conversations/{id}/messages")]
    [ServiceFilter(typeof(SupportExceptionFilter))]
    public async Task<ActionResult<SupportLegacyReplyResponse>>
        SendCustomerMessage(
            int id,
            [FromBody] SendSupportMessageRequest request)
    {
        return Ok(SupportLegacyReplyResponse.From(await _replies.ReplyAsync(id, request, HttpContext.RequestAborted)));
    }

    // =========================================================
    // STAFF
    // =========================================================

    // GET /api/staff/conversations/unassigned
    [HttpGet("api/staff/conversations/unassigned")]
    [ServiceFilter(typeof(SupportExceptionFilter))]
    public async Task<ActionResult<List<ConversationDto>>>
        GetUnassignedConversations()
    {
        var conversations = await _reads.LegacyInboxAsync(false, HttpContext.RequestAborted);

        return Ok(conversations);
    }

    // GET /api/staff/conversations/assigned-to-me
    [HttpGet("api/staff/conversations/assigned-to-me")]
    [ServiceFilter(typeof(SupportExceptionFilter))]
    public async Task<ActionResult<List<ConversationDto>>>
        GetAssignedConversations()
    {
        var conversations = await _reads.LegacyInboxAsync(true, HttpContext.RequestAborted);

        return Ok(conversations);
    }

    // GET /api/staff/conversations/{id}/messages
    [HttpGet("api/staff/conversations/{id}/messages")]
    [ServiceFilter(typeof(SupportExceptionFilter))]
    public async Task<ActionResult<List<MessageDto>>>
        GetStaffMessages(
        int id,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await _reads.LegacyMessagesAsync(id, page, pageSize, HttpContext.RequestAborted);

        return Ok(result);
    }

    // POST /api/staff/conversations/{id}/assign
    [HttpPost("api/staff/conversations/{id}/assign")]
    [ServiceFilter(typeof(SupportExceptionFilter))]
    public async Task<IActionResult>
        AssignConversation(int id, [FromBody] ClaimSupportConversationRequest request)
    {
        await _administration.ClaimAsync(id, request, HttpContext.RequestAborted);

        return NoContent();
    }

    // PATCH /api/staff/conversations/{id}/status
    [HttpPatch("api/staff/conversations/{id}/status")]
    [ServiceFilter(typeof(SupportExceptionFilter))]
    public async Task<IActionResult>
        UpdateConversationStatus(
            int id,
            [FromBody] UpdateStatusRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Status is null || !Enum.IsDefined(request.Status.Value))
        {
            throw new ArgumentException("Invalid Support status.");
        }
        await _administration.ChangeStatusAsync(id, new UpdateSupportConversationStatusRequest
        {
            Status = SupportStatusContract.ToApi(request.Status.Value),
            ExpectedVersion = request.ExpectedVersion,
            Reason = request.Reason
        }, HttpContext.RequestAborted);

        return NoContent();
    }

    // POST /api/staff/conversations/{id}/messages
    [HttpPost("api/staff/conversations/{id}/messages")]
    [ServiceFilter(typeof(SupportExceptionFilter))]
    public async Task<ActionResult<SupportLegacyReplyResponse>>
        SendStaffMessage(
            int id,
            [FromBody] SendSupportMessageRequest request)
    {
        return Ok(SupportLegacyReplyResponse.From(await _replies.ReplyAsync(id, request, HttpContext.RequestAborted)));
    }
}
