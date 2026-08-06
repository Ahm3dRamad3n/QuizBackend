using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QuizBackend.DTOs;
using QuizBackend.Services;
using System.Security.Claims;

namespace QuizBackend.Controllers;

[ApiController]
[Route("api/admin/bans")]
[EnableRateLimiting("PerUser")]
public class AdminBansController : ControllerBase
{
    private readonly BanManager _banManager;
    private readonly string _adminEmail;

    public AdminBansController(BanManager banManager, IConfiguration configuration)
    {
        _banManager = banManager;
        _adminEmail = configuration["AdminEmail"] ?? "no-admin-set";
    }

    private bool IsAdmin()
    {
        var userEmail = User.FindFirstValue("email") ?? User.FindFirstValue(ClaimTypes.Email);
        return string.Equals(userEmail, _adminEmail, StringComparison.OrdinalIgnoreCase);
    }

    private void ApplyFullyBan()
    {
        var userId = User.GetFirebaseUserId();
        if (userId != null)
        {
            _banManager.FullyBanned.Add(userId);
        }

        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (ipAddress != null)
        {
            _banManager.FullyBanned.Add(ipAddress);
        }
    }

    [HttpGet("all")]
    public async Task<ActionResult<List<BanUserDto>>> GetAllBannedUsers()
    {
        if (!IsAdmin())
        {
            ApplyFullyBan();
            return Forbid(); // ده هيفعل حدث الـ OnForbidden وهيبعتلك إيميل تحذيري!
        }

        var bannedUsers = await _banManager.GetAllBannedUsersAsync();
        return Ok(bannedUsers);
    }

    [HttpGet("currently")]
    public async Task<ActionResult<List<BanUserDto>>> GetCurrentlyBannedUsers()
    {
        if (!IsAdmin())
        {
            ApplyFullyBan();
            return Forbid(); // ده هيفعل حدث الـ OnForbidden وهيبعتلك إيميل تحذيري!
        }

        var bannedUsers = await _banManager.GetCurrentlyBannedUsersAsync();
        return Ok(bannedUsers);
    }

    [HttpPost("{identifier}/unban")]
    public async Task<IActionResult> UnbanUser(string identifier)
    {
        if (!IsAdmin())
        {
            ApplyFullyBan();
            return Forbid(); // ده هيفعل حدث الـ OnForbidden وهيبعتلك إيميل تحذيري!
        }

        await _banManager.RemoveBanAsync(identifier);
        return Ok(new { message = $"✅ تم رفع الحظر للمعرف: {identifier}" });
    }

    [HttpPost("{identifier}/reduce")]
    public async Task<IActionResult> ReduceBan(string identifier)
    {
        if (!IsAdmin())
        {
            ApplyFullyBan();
            return Forbid();
        }

        await _banManager.ReduceBanLevelAsync(identifier);
        return Ok(new { message = $"📉 تم تخفيض مستوى الحظر للمعرف: {identifier}" });
    }
}