using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed record VoucherActiveRequest(bool IsActive);

[ApiController]
[Authorize(Policy = Permissions.ViewVouchers)]
[Route("api/admin/vouchers")]
public sealed class AdminVouchersController(VoucherAdminService vouchers) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> List(
        int skip = 0,
        int take = 20,
        string? search = null,
        string? status = null,
        string? discountType = null) =>
            Execute(async () => await vouchers.ListAsync(
            skip,
            take,
            search,
            status,
            discountType));
    [HttpGet("{id:int}/usages")]
    public Task<IActionResult> Usages(
        int id,
        int skip = 0,
        int take = 20) =>
        Execute(async () => await vouchers.UsagesAsync(
        id,
        skip,
        take,
        VenueAccess.IsAdmin(User)));
    [HttpPost, Authorize(Policy = Permissions.ManageVouchers)]
    public Task<IActionResult> Create(VoucherWriteRequest request) =>
        Execute(async () => await vouchers.SaveAsync(null, request), 201);
    [HttpPut("{id:int}"), Authorize(Policy = Permissions.ManageVouchers)]
    public Task<IActionResult> Update(
        int id,
        VoucherWriteRequest request) =>
        Execute(async () => await vouchers.SaveAsync(id, request));
    [HttpPatch("{id:int}/active"), Authorize(Policy = Permissions.ManageVouchers)]
    public Task<IActionResult> Active(
        int id,
        VoucherActiveRequest request) =>
        Execute(async () => await vouchers.SetActiveAsync(id, request.IsActive));
    private async Task<IActionResult> Execute(Func<Task<object>> operation, int status = 200)
    {
        try
        {
            return StatusCode(status, await operation());
        }
        catch (BookingRequestException failure)
        {
            return StatusCode(failure.StatusCode, new
            {
                message = failure.Message
            });
        }
    }
}
