using Microsoft.Extensions.Configuration;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography.Xml;

namespace QuizBackend.Services;

public class EmailAlertService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;


    public EmailAlertService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _configuration = configuration;
    }

    public async Task SendRateLimitAlertAsync(string userId, string ipAddress, string email, string name, string endpoint)
    {
        var url = "https://api.emailjs.com/api/v1.0/email/send";

        var payload = new
        {
            service_id = _configuration["EmailJs:ServiceId"],
            template_id = _configuration["EmailJs:RateLimitTemplateId"],
            user_id = _configuration["EmailJs:PublicKey"],
            accessToken = _configuration["EmailJs:PrivateKey"],
            template_params = new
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
    public async Task SendForbiddenAlertAsync(string userId, string ipAddress, string email, string name, string endpoint)
    {
        var url = "https://api.emailjs.com/api/v1.0/email/send";

        var payload = new
        {
            service_id = _configuration["EmailJs:ServiceId"],
            template_id = _configuration["EmailJs:ForbiddenTemplateId"],
            user_id = _configuration["EmailJs:PublicKey"],
            accessToken = _configuration["EmailJs:PrivateKey"],
            template_params = new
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