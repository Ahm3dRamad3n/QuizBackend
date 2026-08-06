using System.Security.Claims;

namespace QuizBackend.Services;

public static class ClaimsPrincipalExtensions
{
    public static string? GetFirebaseUserId(this ClaimsPrincipal principal)
    {
        return principal.FindFirstValue("user_id")
            ?? principal.FindFirstValue("sub")
            ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
    }
}