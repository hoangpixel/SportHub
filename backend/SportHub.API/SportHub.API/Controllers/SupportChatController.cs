using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs;
using SportHub.API.Services.Interfaces;
using SportHub.API.Helpers;

namespace SportHub.API.Controllers;

[ApiController]
[Authorize]
public class SupportChatController : ControllerBase
{
    private readonly ISupportChatService _supportChatService;
    private readonly ICurrentUserService _currentUserService;

    public SupportChatController(
        ISupportChatService supportChatService,
        ICurrentUserService currentUserService)
    {
        _supportChatService = supportChatService;
        _currentUserService = currentUserService;
    }


    // =========================================================
    // CUSTOMER
    // =========================================================

    // POST /api/customer/conversations
    [HttpPost("api/customer/conversations")]
    [Authorize(Roles = "USER", Policy = Permissions.ViewSupport)]
    public async Task<ActionResult<ConversationDto>> 
        CreateCustomerConversation()
    {
        var customerId = _currentUserService.UserId;

        var conversation = 
            await _supportChatService
                .CreateConversationAsync(customerId);

        return Ok(conversation);
    }

    // GET /api/customer/conversations
    [HttpGet("api/customer/conversations/my")]
    [Authorize(Roles = "USER", Policy = Permissions.ViewSupport)]
    public async Task<ActionResult<ConversationDto>> 
        GetCustomerConversations()
    {
        var customerId = _currentUserService.UserId;

        var conversation = 
            await _supportChatService
                .GetCustomerConversationsAsync(customerId);

        return Ok(conversation);
    }

    // GET /api/customer/conversation/{id}/messages
    [HttpGet("api/customer/conversations/{id}/messages")]
    [Authorize(Policy = Permissions.ViewSupport)]
    public async Task<IActionResult> GetMessages(
        int id,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var userId = _currentUserService.UserId;

        var result = await _supportChatService.GetMessagesAsync(
            id, userId, page, pageSize);

        return Ok(result);
    }

    // POST /api/customer/conversations/{id}/messages
    [HttpPost("api/customer/conversations/{id}/messages")]
    [Authorize(Roles = "USER", Policy = Permissions.ViewSupport)]
    public async Task<ActionResult<MessageDto>>
        SendCustomerMessage(
            int id, 
            [FromBody] SendMessageRequest request)
    {
        var customerId = _currentUserService.UserId;

        var message = 
            await _supportChatService
                .SendMessageAsync(
                    id,
                    customerId,
                    request.Content);

        return Ok(message);
    }

    // =========================================================
    // STAFF
    // =========================================================

    // GET /api/staff/conversations/unassigned
    [HttpGet("api/staff/conversations/unassigned")]
    [Authorize(Roles = "STAFF, ADMIN", Policy = Permissions.ViewSupport)]
    public async Task<ActionResult<List<ConversationDto>>>
        GetUnassignedConversations()
    {
        var conversations = 
            await _supportChatService
                .GetUnassignedConversationsAsync();

        return Ok(conversations);
    }

    // GET /api/staff/conversations/assigned-to-me
    [HttpGet("api/staff/conversations/assigned-to-me")]
    [Authorize(Roles = "STAFF, ADMIN", Policy = Permissions.ViewSupport)]
    public async Task<ActionResult<List<ConversationDto>>>
        GetAssignedConversations()
    {
        var staffId = _currentUserService.UserId;

        var conversations = 
            await _supportChatService
                .GetAssignedConversationsAsync(staffId);

        return Ok(conversations);
    }

    // GET /api/staff/conversations/{id}/messages
    [HttpGet("api/staff/conversations/{id}/messages")]
    [Authorize(Roles = "STAFF,ADMIN", Policy = Permissions.ViewSupport)]
    public async Task<ActionResult<List<MessageDto>>>
        GetStaffMessages(
        int id,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var userId = _currentUserService.UserId;

        var result = await _supportChatService.GetMessagesAsync(
            id, userId, page, pageSize);

        return Ok(result);
    }

    // POST /api/staff/conversations/{id}/assign
    [HttpPost("api/staff/conversations/{id}/assign")]
    [Authorize(Roles = "STAFF,ADMIN", Policy = Permissions.ManageSupport)]
    public async Task<IActionResult>
        AssignConversation(int id)
    {
        var staffId = _currentUserService.UserId;

        await _supportChatService
            .AssignStaffAsync(id, staffId);

        return NoContent();
    }

    // POST /api/staff/conversations/{id}/status
    [HttpPatch("api/staff/conversations/{id}/status")]
    [Authorize(Roles = "STAFF, ADMIN", Policy = Permissions.ManageSupport)]
    public async Task<IActionResult>
        UpdateConversationStatus(
            int id,
            [FromBody] UpdateStatusRequest request)
    {
        await _supportChatService
            .UpdateStatusAsync(id, request.Status);

        return NoContent();
    }

    // POST /api/staff/conversations/{id}/messages
    [HttpPost("api/staff/conversations/{id}/messages")]
    [Authorize(Roles = "STAFF,ADMIN", Policy = Permissions.ManageSupport)]
    public async Task<ActionResult<MessageDto>>
        SendStaffMessage(
            int id,
            [FromBody] SendMessageRequest request)
    {
        var staffId = _currentUserService.UserId;

        var message =
            await _supportChatService
                .SendMessageAsync(
                    id,
                    staffId,
                    request.Content);

        return Ok(message);
    }
}
