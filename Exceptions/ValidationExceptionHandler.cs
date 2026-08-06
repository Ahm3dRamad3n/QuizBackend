using Microsoft.AspNetCore.Diagnostics;
using System.Net;

namespace QuizBackend.Exceptions;

public class ValidationExceptionHandler : IExceptionHandler
{
    private readonly ILogger<ValidationExceptionHandler> _logger;

    public ValidationExceptionHandler(ILogger<ValidationExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // 🚨 نتحقق: هل الخطأ بسبب الـ Validation؟
        if (exception is not CustomValidationException validationException)
        {
            return false; // 👈 مرر الخطأ للمعالج التالي
        }

        _logger.LogWarning(validationException, "⚠️ Validation failed for request: {Path}", httpContext.Request.Path);

        var response = new
        {
            StatusCode = (int)HttpStatusCode.BadRequest, // 400
            Message = validationException.Message,
            Errors = validationException.Errors // يرجع قائمة الحقول والأخطاء بالتفصيل للـ Frontend
        };

        httpContext.Response.ContentType = "application/json";
        httpContext.Response.StatusCode = response.StatusCode;

        await httpContext.Response.WriteAsJsonAsync(response, cancellationToken);

        return true; // 👈 تم التعامل معه بنجاح
    }
}