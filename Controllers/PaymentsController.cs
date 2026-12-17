using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rabbent.Api.DTOs;
using Rabbent.Api.Services;

namespace Rabbent.Api.Controllers;

[ApiController]
[Route("api/payments")]
public class PaymentsController : ControllerBase
{
    private readonly IPaymentService _payments;

    public PaymentsController(IPaymentService payments)
    {
        _payments = payments;
    }

    [HttpGet("manual-methods")]
    [AllowAnonymous]
    public async Task<IActionResult> GetManualMethods()
    {
        return Ok(await _payments.GetPublicSettingsAsync());
    }

    [HttpGet("admin/settings")]
    [Authorize(Roles = Models.Roles.Admin)]
    public async Task<IActionResult> GetAdminSettings()
    {
        return Ok(await _payments.GetAdminSettingsAsync());
    }

    [HttpPut("admin/settings")]
    [Authorize(Roles = Models.Roles.Admin)]
    public async Task<IActionResult> UpdateSetting([FromBody] UpdatePaymentSettingRequest request)
    {
        return Ok(await _payments.UpdateSettingAsync(request));
    }
}
