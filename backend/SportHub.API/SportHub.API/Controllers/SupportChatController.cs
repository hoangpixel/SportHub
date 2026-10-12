using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs;
using SportHub.API.Enums;
using SportHub.API.Services.Interfaces;
using System.Security.Claims;

namespace SportHub.API.Controllers;

[ApiController]
public class SupportChatController : ControllerBase
{
    private readonly ISupportChatService _supportChatService;
    
    public SupportChatController(
        ISupportChatService supportChatService)
    {
        _supportChatService = supportChatService;
    }


    // =========================================================
    // CUSTOMER
    // =========================================================

    // POST /api/customer/conversations
    [HttpPost("api/customer/conversations")]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<ConversationDto>> 
        CreateCustomerConversation()
    {
        var customerId = GetCurrentUserId();

        var conversation = 
            await _supportChatService
                .CreateConversationAsync(customerId);

        return Ok(conversation);
    }

    // GET /api/customer/conversations
    [HttpGet("api/customer/conversations/my")]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<ConversationDto>> 
        GetCustomerConversations()
    {
        var customerId = GetCurrentUserId();

        var conversation = 
            await _supportChatService
                .GetCustomerConversationsAsync(customerId);

        return Ok(conversation);
    }

    // GET /api/customer/conversation/{id}/messages
    [HttpGet("api/customer/conversations/{id}/messages")]
    public async Task<IActionResult> GetMessages(
        int id,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var userId = GetCurrentUserId();

        var result = await _supportChatService.GetMessagesAsync(
            id, userId, page, pageSize);

        return Ok(result);
    }

    // POST /api/customer/conversations/{id}/messages
    [HttpPost("api/customer/conversations/{id}/messages")]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<MessageDto>>
        SendCustomerMessage(
            int id, 
            [FromBody] SendMessageRequest request)
    {
        var customerId = GetCurrentUserId();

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
    [Authorize(Roles = "Staff, Admin")]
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
    [Authorize(Roles = "Staff, Admin")]
    public async Task<ActionResult<List<ConversationDto>>>
        GetAssignedConversations()
    {
        var staffId = GetCurrentUserId();

        var conversations = 
            await _supportChatService
                .GetAssignedConversationsAsync(staffId);

        return Ok(conversations);
    }

    // GET /api/staff/conversations/{id}/messages
    // [HttpGet("api/staff/conversations/{id}/messages")]
    // [Authorize(Roles = "Staff,Admin")]
    // public async Task<ActionResult<List<MessageDto>>>
    //     GetStaffMessages(
    //     int id,
    //     [FromQuery] int page = 1,
    //     [FromQuery] int pageSize = 20)
    // {
    //     var userId = GetCurrentUserId();

    //     var result = await _supportChatService.GetMessagesAsync(
    //         id, userId, page, pageSize);

    //     return Ok(result);
    // }

    // POST /api/staff/conversations/{id}/assign
    [HttpPost("api/staff/conversations/{id}/assign")]
    [Authorize(Roles = "Staff,Admin")]
    public async Task<IActionResult>
        AssignConversation(int id)
    {
        var staffId = GetCurrentUserId();

        await _supportChatService
            .AssignStaffAsync(id, staffId);

        return NoContent();
    }

    // POST /api/staff/conversations/{id}/status
    [HttpPatch("api/staff/conversations/{id}/status")]
    [Authorize(Roles = "Staff, Admin")]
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
    [Authorize(Roles = "Staff,Admin")]
    public async Task<ActionResult<MessageDto>>
        SendStaffMessage(
            int id,
            [FromBody] SendMessageRequest request)
    {
        var staffId = GetCurrentUserId();

        var message =
            await _supportChatService
                .SendMessageAsync(
                    id,
                    staffId,
                    request.Content);

        return Ok(message);
    }

    // =========================================================
    // HELPER
    // =========================================================

    private int GetCurrentUserId()
    {
        var userId = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            throw new UnauthorizedAccessException(
                "User ID not found in token.");
        }

        return int.Parse(userId);
    }
}