using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Builder;

namespace QuizBackend.Services
{
    // الكلاس اللي بيجيب مفاتيح جوجل
    public static class AppCheckKeyManager
    {
        private static JsonWebKeySet _jwks;
        private static DateTime _lastFetch = DateTime.MinValue;
        private static readonly HttpClient _httpClient = new HttpClient();

        public static async Task<IEnumerable<SecurityKey>> GetKeysAsync()
        {
            if (_jwks == null || (DateTime.UtcNow - _lastFetch).TotalHours > 6)
            {
                var json = await _httpClient.GetStringAsync("https://firebaseappcheck.googleapis.com/v1/jwks");
                _jwks = new JsonWebKeySet(json);
                _lastFetch = DateTime.UtcNow;
            }
            return _jwks.GetSigningKeys();
        }
    }

    public class AppCheckMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly string _projectNumber;

        public AppCheckMiddleware(RequestDelegate next, string projectNumber)
        {
            _next = next;
            _projectNumber = projectNumber;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            if (!context.Request.Headers.TryGetValue("X-Firebase-AppCheck", out var appCheckToken))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "text/plain; charset=utf-8"; 
                await context.Response.WriteAsync("App Check token is missing. Missing token."); 
                return;
            }

            try
            {
                var keys = await AppCheckKeyManager.GetKeysAsync();
                var tokenHandler = new JwtSecurityTokenHandler();

                var validationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = $"https://firebaseappcheck.googleapis.com/{_projectNumber}",
                    ValidateAudience = true,
                    ValidAudience = $"projects/{_projectNumber}",
                    ValidateLifetime = true,
                    IssuerSigningKeys = keys
                };

                tokenHandler.ValidateToken(appCheckToken, validationParameters, out _);
                await _next(context);
            }
            catch (Exception)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync("Invalid App Check Token. Access Denied."); 
                return;
            }
        }
    }

    // دي الحركة السحرية اللي هتخلينا نستدعيه بسطر واحد
    public static class AppCheckExtensions
    {
        public static IApplicationBuilder UseFirebaseAppCheck(this IApplicationBuilder builder, string projectNumber)
        {
            return builder.UseMiddleware<AppCheckMiddleware>(projectNumber);
        }
    }
}