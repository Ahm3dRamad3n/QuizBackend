using Google.Cloud.Firestore;
using Grpc.Core;
using Microsoft.AspNetCore.Diagnostics;
using System.Net;

namespace QuizBackend.Exceptions;

public class FirestoreExceptionHandler : IExceptionHandler
{
    private readonly ILogger<FirestoreExceptionHandler> _logger;

    public FirestoreExceptionHandler(ILogger<FirestoreExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // 🚨 نتحقق: هل الخطأ قادم من Firestore/gRPC؟
        if (exception is not RpcException rpcException)
        {
            return false; // 👈 لو مش خطأ فايربيز، رجع false عشان يمر للمُعالج اللي بعده في السلسلة
        }

        _logger.LogError(rpcException, "❌ Firestore/gRPC Database Error: {StatusDetail}", rpcException.Status.Detail);

        var response = new
        {
            StatusCode = (int)HttpStatusCode.ServiceUnavailable, // 503
            Message = "Database service is temporarily unavailable. Please try again later.",
            // يعرض تفاصيل الخطأ (مفيد جداً في بيئة التطوير لمعرفة لو المشكلة في الـ Rules)
            DetailedError = rpcException.Status.Detail
        };

        httpContext.Response.ContentType = "application/json";
        httpContext.Response.StatusCode = response.StatusCode;

        await httpContext.Response.WriteAsJsonAsync(response, cancellationToken);

        return true; // 👈 رجعنا true لأننا عالجنا الخطأ هنا بنجاح والرحلة انتهت
    }
}