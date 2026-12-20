using FirebaseAdmin;
using FirebaseAdmin.Auth;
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
    private readonly FirebaseApp _firebaseApp;
    private readonly string _adminEmail;

    public AdminBansController(BanManager banManager, IConfiguration configuration, FirebaseApp firebaseApp)
    {
        _banManager = banManager;
        _firebaseApp = firebaseApp;
        _adminEmail = configuration["AdminEmail"] ?? "no-admin-set";
    }

    private bool IsAdmin()
    {
        var userEmail = User.FindFirstValue("email") ?? User.FindFirstValue(ClaimTypes.Email);
        return string.Equals(userEmail, _adminEmail, StringComparison.OrdinalIgnoreCase);
    }

    [HttpGet("all")]
    public async Task<ActionResult<List<BanUserDto>>> GetAllBannedUsers()
    {
        if (!IsAdmin())
        {
            return Forbid(); 
        }

        var bannedUsers = await _banManager.GetAllBannedUsersAsync();
        return Ok(bannedUsers);
    }

    [HttpGet("currently")]
    public async Task<ActionResult<List<BanUserDto>>> GetCurrentlyBannedUsers()
    {
        if (!IsAdmin())
        {
            return Forbid(); 
        }

        var bannedUsers = await _banManager.GetCurrentlyBannedUsersAsync();
        return Ok(bannedUsers);
    }

    [HttpPost("{identifier}/unban")]
    public async Task<IActionResult> UnbanUser(string identifier)
    {
        if (!IsAdmin())
        {
            return Forbid(); 
        }

        await _banManager.RemoveBanAsync(identifier);
        return Ok(new { message = $"✅ تم رفع الحظر للمعرف: {identifier}" });
    }

    [HttpPost("{identifier}/reduce")]
    public async Task<IActionResult> ReduceBan(string identifier)
    {
        if (!IsAdmin())
        {
            return Forbid();
        }

        await _banManager.ReduceBanLevelAsync(identifier);
        return Ok(new { message = $"📉 تم تخفيض مستوى الحظر للمعرف: {identifier}" });
    }

    // الحظر الدائم: أدمن موثّق بس
    [HttpPost("{identifier}/permanent-ban")]
    public async Task<IActionResult> PermanentBan(string identifier)
    {
        if (!IsAdmin())
            return Forbid();

        if (string.IsNullOrWhiteSpace(identifier) || identifier.Length > 128 || identifier.Contains('/'))
            return BadRequest(new { message = "معرف غير صالح." });

        var uid = identifier.Trim();
        var auth = FirebaseAuth.GetAuth(_firebaseApp);

        try
        {
            if (uid.Contains('@'))
                uid = (await auth.GetUserByEmailAsync(uid)).Uid;
            else
                await auth.GetUserAsync(uid);
        }
        catch (FirebaseAuthException ex)
            when (ex.AuthErrorCode == AuthErrorCode.UserNotFound ||
                  ex.AuthErrorCode == AuthErrorCode.EmailNotFound)
        {
            return NotFound($"مفيش حساب مسجل بالمعرّف: {identifier}");
        }

        var bannedUntil = await _banManager.ApplyPermanentBanAsync(uid);
        return Ok(new { message = $"⛔️ تم الحظر الدائم للمعرف: {identifier}", bannedUntil, uid });
    }
}
