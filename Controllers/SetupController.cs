using Booking.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Booking.Api.Controllers;

/// <summary>
/// راه‌اندازی از طریق URL — معادل SetupController در Laravel:
///   GET  /setup           → migration + seed
///   GET  /setup?fresh=1   → drop و ساخت از نو + seed
///   POST /setup           → همان رفتار
/// </summary>
[ApiController]
public class SetupController : ControllerBase
{
    private readonly SetupService _setup;
    private readonly IConfiguration _config;
    private readonly IWebHostEnvironment _env;

    public SetupController(SetupService setup, IConfiguration config, IWebHostEnvironment env)
    {
        _setup = setup;
        _config = config;
        _env = env;
    }

    [HttpGet("setup")]
    [HttpPost("setup")]
    public async Task<IActionResult> Run([FromQuery] bool? fresh)
    {
        if (!_config.GetValue("SETUP_ENABLED", true))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                ok = false,
                message = "مسیر setup با SETUP_ENABLED=false غیرفعال شده است.",
            });
        }

        var wantFresh = fresh == true;
        if (wantFresh && _env.IsProduction() && !_config.GetValue("ALLOW_DESTRUCTIVE_SETUP", false))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                ok = false,
                message = "در production اجازه‌ی fresh وجود ندارد. ALLOW_DESTRUCTIVE_SETUP=true بگذار.",
            });
        }

        try
        {
            var result = await _setup.RunAsync(wantFresh);
            return Ok(result);
        }
        catch (Exception ex)
        {
            return StatusCode(StatusCodes.Status500InternalServerError, new
            {
                ok = false,
                message = "خطا در اجرای migration/seed: " + ex.Message,
            });
        }
    }
}
