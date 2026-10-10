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
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<List<MessageDto>>>
        GetCustomerMessages(int id)
    {
        var customerId = GetCurrentUserId();

        var messages = 
            await _supportChatService
                .GetMessagesAsync(id, customerId);

        return Ok(messages);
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

