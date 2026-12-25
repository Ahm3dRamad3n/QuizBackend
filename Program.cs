using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using QuizBackend.Services;
//using FirebaseAdmin.AppCheck;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;

// 1. إيقاف الترجمة التلقائية للحقول وقراءة الـ Raw Claims مباشرة
JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();

var builder = WebApplication.CreateBuilder(args);

DotNetEnv.Env.Load();
builder.Configuration.AddEnvironmentVariables();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// تطبيق الحماية تلقائياً على كل الكنترولرات
builder.Services.AddControllers(options => options.Filters.Add(new AuthorizeFilter()));

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowSpecificOrigins", policy =>
    {
        policy.WithOrigins(
                "https://ahm3dramad3n.github.io",
                "http://localhost:5500",
                "http://127.0.0.1:5500"
              )
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var firebaseProjectNumber = builder.Configuration["Firebase:ProjectNumber"]
    ?? throw new InvalidOperationException("Firebase:ProjectNumber is missing.");

var firebaseProjectId = builder.Configuration["Firebase:ProjectId"]
    ?? throw new InvalidOperationException("Firebase:ProjectId is missing.");

var credentialsJson = builder.Configuration["Firebase:CredentialsJson"]
    ?? throw new InvalidOperationException("Firebase:CredentialsJson is missing.");

builder.Services.AddSingleton(sp =>
{
    var app = FirebaseApp.DefaultInstance;
    if (app is not null)
    {
        return app;
    }

    return FirebaseApp.Create(new AppOptions
    {
        ProjectId = firebaseProjectId,
        Credential = GoogleCredential.FromJson(credentialsJson)
    });
});

builder.Services.AddSingleton(_ => new Google.Cloud.Firestore.FirestoreDbBuilder
{
    ProjectId = firebaseProjectId,
    JsonCredentials = credentialsJson
}.Build());

builder.Services.AddSingleton<BanManager>();
builder.Services.AddScoped<FirestoreDataStore>();
builder.Services.AddHttpClient<EmailAlertService>();
builder.Services.AddHostedService<ExpiredQuizCleanupService>();

// إعداد الـ Rate Limiter مع تحديثات الـ BanManager الجديدة
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var ipKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown-ip";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"ip:{ipKey}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 100,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    options.AddPolicy("PerUser", context =>
    {
        var userKey = context.User?.GetFirebaseUserId()
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown-user";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"user:{userKey}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    options.OnRejected = async (context, cancellationToken) =>
    {
        var httpContext = context.HttpContext;
        var banManager = httpContext.RequestServices.GetRequiredService<BanManager>();
        var emailService = httpContext.RequestServices.GetRequiredService<EmailAlertService>();

        var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString();
        var user = httpContext.User;

        var userId = user.GetFirebaseUserId();
        var userEmail = user.FindFirstValue(ClaimTypes.Email) ?? "default@example.com";
        var userName = user.FindFirstValue("name") ?? "Unknown Name";
        var endpoint = httpContext.Request.Path;

        // ✅ إصلاح: استدعاء الدوال كـ Async وتأمين الحظر المتتالي
        var banUntilIp = await banManager.ApplyBanAsync(ipAddress);
        var banUntilUser = await banManager.ApplyBanAsync(userId);
        var finalBanTime = banUntilIp > banUntilUser ? banUntilIp : banUntilUser;

        // إرسال إيميل التنبيه في الخلفية
        _ = Task.Run(async () =>
        {
            await emailService.SendRateLimitAlertAsync(userId ?? "Anonymous", ipAddress ?? "Unknown_IP", userEmail, userName, endpoint);
        }, cancellationToken);

        httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await httpContext.Response.WriteAsJsonAsync(new
        {
            message = "Too many requests. You have been temporarily blocked.",
            bannedUntil = finalBanTime
        }, cancellationToken);
    };
});

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
    .AddJwtBearer(options =>
    {
        options.Authority = $"https://securetoken.google.com/{firebaseProjectId}";

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = $"https://securetoken.google.com/{firebaseProjectId}",
            ValidateAudience = true,
            ValidAudience = firebaseProjectId,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "sub"
        };

        options.Events = new JwtBearerEvents
        {
            OnForbidden = context =>
            {
                var httpContext = context.HttpContext;
                var user = httpContext.User;

                var userId = user?.GetFirebaseUserId();
                var userEmail = user?.FindFirstValue(ClaimTypes.Email) ?? "default@example.com";
                var userName = user?.FindFirstValue("name") ?? "Unknown Name";
                var endpoint = httpContext.Request.Path;
                var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString();

                var emailService = httpContext.RequestServices.GetRequiredService<EmailAlertService>();
                var banManager = httpContext.RequestServices.GetRequiredService<BanManager>();

                // ✅ إصلاح: تحويل العمليات إلى Async لمنع تعليق السيرفر (Deadlock)
                _ = Task.Run(async () =>
                {
                    await banManager.ApplyBanAsync(ipAddress);
                    await banManager.ApplyBanAsync(userId);
                    await emailService.SendForbiddenAlertAsync(userId ?? "Anonymous", ipAddress ?? "Unknown_IP", userEmail, userName, endpoint);
                });

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddExceptionHandler<QuizBackend.Exceptions.FirestoreExceptionHandler>();
builder.Services.AddExceptionHandler<QuizBackend.Exceptions.ValidationExceptionHandler>();
builder.Services.AddExceptionHandler<QuizBackend.Exceptions.GlobalExceptionHandler>(); // الأخير دائماً

builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors("AllowSpecificOrigins");

//app.Use(async (context, next) =>
//{
//    if (!context.Request.Headers.TryGetValue("X-Firebase-AppCheck", out var appCheckToken))
//    {
//        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
//        await context.Response.WriteAsync("App Check token is missing.");
//        return;
//    }

//    try
//    {
//        await FirebaseAppCheck.DefaultInstance.VerifyTokenAsync(appCheckToken);
//        await next(context);
//    }
//    catch (Exception)
//    {
//        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
//        await context.Response.WriteAsync("Invalid App Check Token.");
//        return;
//    }
//});

app.UseFirebaseAppCheck(firebaseProjectNumber);

app.UseAuthentication();

// (Global Ban Middleware)
app.Use(async (context, next) =>
{
    var banManager = context.RequestServices.GetRequiredService<BanManager>();

    var ipAddress = context.Connection.RemoteIpAddress?.ToString() ?? "Unknown_IP";
    var userId = context.User?.GetFirebaseUserId();

    bool isIpBanned = banManager.IsBanned(ipAddress, out var ipBanTime);
    bool IsLoggedIn = !string.IsNullOrEmpty(userId);
    bool isUserBanned = banManager.IsBanned(userId, out var userBanTime);


    if ((IsLoggedIn && isUserBanned) || (!IsLoggedIn && isIpBanned))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new
        {
            message = "Access denied. Your IP/Account is temporarily blocked due to suspicious activity.",
            bannedUntil = ipBanTime ?? userBanTime
        });
        return;
    }

    await next(context);
});

app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers().RequireRateLimiting("PerUser");

await app.Services.GetRequiredService<BanManager>().LoadBannedUsersAsync();
app.Run();