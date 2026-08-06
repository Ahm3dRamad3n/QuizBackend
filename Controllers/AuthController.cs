using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QuizBackend.Services;
using System.Security.Claims;

namespace QuizBackend.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting("PerUser")]
public class AuthController : ControllerBase
{
    private readonly FirestoreDataStore _store;

    public AuthController(FirestoreDataStore store)
    {
        _store = store;
    }

    [HttpPost("delete-account")]
    public async Task<IActionResult> DeleteAccount(CancellationToken cancellationToken)
    {
        var userId = User.GetFirebaseUserId();

        if (userId is null)
        {
            return Unauthorized();
        }

        await _store.DeleteAllQuizzesForUserAsync(userId, cancellationToken);

        return NoContent(); // 204 Success
    }
}