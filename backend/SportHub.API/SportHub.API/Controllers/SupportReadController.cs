using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Support;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController, Authorize, ServiceFilter(typeof(SupportExceptionFilter))]
public sealed class SupportReadController(ISupportReadService reads) : ControllerBase
{
    [HttpGet("api/support/conversations/my")]
    public Task<SupportReadPage<SupportConversationResponse>> My(
        [FromQuery] int page = 0,
        [FromQuery] int size = 10,
        CancellationToken token = default) =>
        reads.MyAsync(
        page,
        size,
        token);
    [HttpGet("api/staff/support/conversations")]
    public Task<SupportReadPage<SupportConversationResponse>> Inbox(
        [FromQuery] string? status = null,
        [FromQuery] int page = 0,
        [FromQuery] int size = 10,
        CancellationToken token = default) =>
        reads.InboxAsync(
        status,
        page,
        size,
        token);
    [HttpGet("api/staff/support/conversations/customers")]
    public Task<SupportReadPage<SupportUserSummary>> Customers(
        [FromQuery] string? keyword = null,
        [FromQuery] int page = 0,
        [FromQuery] int size = 10,
        CancellationToken token = default) =>
        reads.CustomersAsync(
        keyword,
        page,
        size,
        token);
    [HttpGet("api/support/conversations/{id}")]
    public Task<SupportConversationResponse> Detail(
        int id,
        CancellationToken token) => reads.DetailAsync(id, token);
    [HttpGet("api/support/conversations/{id}/messages")]
    public Task<SupportReadPage<SupportMessageResponse>> Messages(
        int id,
        [FromQuery] int page = 0,
        [FromQuery] int size = 30,
        CancellationToken token = default) =>
        reads.MessagesAsync(
        id,
        page,
        size,
        token);
}
