using Microsoft.Extensions.Configuration;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;

namespace QuizBackend.Services;

public class EmailAlertService
{
    private readonly HttpClient _httpClient;
    private readonly string _publicKey = "YOUR_PUBLIC_KEY"; // Replace
    private readonly string _privateKey = "YOUR_PRIVATE_KEY"; // Replace
    private readonly string _rateLimitTemplateId = "ratelimit"; // Replace
    private readonly string _forbiddenTemplateId = "forbidden"; // Replace

    public EmailAlertService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _publicKey = configuration["Emaily:PublicKey"] ?? throw new ArgumentNullException("Emaily:PublicKey is not configured.");
        _privateKey = configuration["Emaily:PrivateKey"] ?? throw new ArgumentNullException("Emaily:PrivateKey is not configured.");
        _rateLimitTemplateId = configuration["Emaily:RateLimitTemplateId"] ?? throw new ArgumentNullException("Emaily:RateLimitTemplateId is not configured.");
        _forbiddenTemplateId = configuration["Emaily:ForbiddenTemplateId"] ?? throw new ArgumentNullException("Emaily:ForbiddenTemplateId is not configured.");
    }

    public async Task SendRateLimitAlertAsync(string userId, string ipAddress, string email, string name, string endpoint)
    {
        await Send(userId, ipAddress, email, name, endpoint, _rateLimitTemplateId);
    }
    public async Task SendForbiddenAlertAsync(string userId, string ipAddress, string email, string name, string endpoint)
    {
        await Send(userId, ipAddress, email, name, endpoint, _forbiddenTemplateId);
    }
    private async Task Send(string userId, string ipAddress, string email, string name, string endpoint, string template)
    {
        var url = $"https://emaily-gec9hbg5hng6a3dx.switzerlandnorth-01.azurewebsites.net/api/submit/{_publicKey}";

        var payload = new
        {
            privateKey = _privateKey,
            templateId = template,
            fields = new
            {
                user_name = name,
                user_email = email,
                user_id_param = userId,
                user_ip_param = ipAddress,
                request_endpoint = endpoint,
                time = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss") + " UTC"
            }
        };

        try
        {
            await _httpClient.PostAsJsonAsync(url, payload);
        }
        catch (Exception)
        {
            // تجاهل الخطأ حتى لا يتعطل السيرفر
        }
    }
}
