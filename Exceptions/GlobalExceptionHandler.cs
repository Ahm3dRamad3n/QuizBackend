using Microsoft.AspNetCore.Diagnostics;
using System.Net;

namespace QuizBackend.Exceptions;

public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // 🚨 هذا هو الملجأ الأخير، يصطاد أي Exception من أي نوع
        _logger.LogError(exception, "❌ Unhandled Global Exception at {Path}: {Message}",
            httpContext.Request.Path, exception.Message);

        var response = new
        {
            StatusCode = (int)HttpStatusCode.InternalServerError, // 500
            Message = "Internal Server Error. Please try again later.",
            DetailedError = exception.Message // (يُخفى في الـ Production للـ Security)
        };

        httpContext.Response.ContentType = "application/json";
        httpContext.Response.StatusCode = response.StatusCode;

        await httpContext.Response.WriteAsJsonAsync(response, cancellationToken);

        return true; // 👈 ننهي السلسلة هنا دائماً
    }
}