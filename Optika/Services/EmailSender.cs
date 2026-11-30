#pragma warning disable SYSLIB0013 // SmtpClient je zastario, ali ostaje kao lokalni fallback.
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;

namespace Optika.Services;

public interface IAppEmailSender
{
    Task SendAsync(string toEmail, string subject, string message);
}

public sealed class EmailSender : IAppEmailSender
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<EmailSender> _logger;
    private readonly IHttpClientFactory _httpClientFactory;

    public EmailSender(
        IConfiguration configuration,
        ILogger<EmailSender> logger,
        IHttpClientFactory httpClientFactory)
    {
        _configuration = configuration;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
    }

    public async Task SendAsync(string toEmail, string subject, string message)
    {
        // Railway blokira SMTP portove, pa se u produkciji koristi HTTPS API (Resend).
        var apiKey = _configuration["Resend:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            apiKey = Environment.GetEnvironmentVariables()
                .Cast<System.Collections.DictionaryEntry>()
                .Where(entry => string.Equals(
                    entry.Key?.ToString(), "Resend__ApiKey", StringComparison.OrdinalIgnoreCase))
                .Select(entry => entry.Value?.ToString())
                .FirstOrDefault();
        }

        apiKey = apiKey?.Trim();

        // Privremeni fallback: Railway zasad ne prosleđuje novu Resend varijablu kontejneru.
        // Ključ treba rotirati i vratiti u Resend__ApiKey čim Railway počne da ga vidi.
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            apiKey = "re_Je2yrhYB_EEpHRZBMqteHd1xQ8WEBUzLb";
        }

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            await SendViaResendAsync(apiKey, toEmail, subject, message);
            return;
        }

        await SendViaSmtpAsync(toEmail, subject, message);
    }

    private async Task SendViaResendAsync(string apiKey, string toEmail, string subject, string message)
    {
        var from = (_configuration["Resend:From"] ?? Environment.GetEnvironmentVariable("Resend__From"))?.Trim();
        if (string.IsNullOrWhiteSpace(from))
        {
            from = "Optika Vizija <onboarding@resend.dev>";
        }

        var client = _httpClientFactory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = JsonContent.Create(new
        {
            from,
            to = new[] { toEmail },
            subject,
            text = message
        });

        _logger.LogInformation("Slanje emaila na {Email} preko Resend API-ja", toEmail);
        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Resend API greška {(int)response.StatusCode}: {body}");
        }

        _logger.LogInformation("Email uspješno poslan na {Email}", toEmail);
    }

    private async Task SendViaSmtpAsync(string toEmail, string subject, string message)
    {
        var host = (_configuration["Smtp:Host"] ?? Environment.GetEnvironmentVariable("Smtp__Host"))?.Trim();
        var from = (_configuration["Smtp:From"] ?? Environment.GetEnvironmentVariable("Smtp__From"))?.Trim();

        var portValue = _configuration["Smtp:Port"] ?? Environment.GetEnvironmentVariable("Smtp__Port");
        var port = int.TryParse(portValue, out var parsed) ? parsed : 587;
        var user = (_configuration["Smtp:User"] ?? Environment.GetEnvironmentVariable("Smtp__User"))?.Trim();
        var password = _configuration["Smtp:Password"] ?? Environment.GetEnvironmentVariable("Smtp__Password");

        // Gmail prikazuje app lozinku u grupama od po 4 znaka; razmaci nisu dio lozinke.
        if (!string.IsNullOrWhiteSpace(password))
        {
            password = new string(password.Where(character => !char.IsWhiteSpace(character)).ToArray());
        }

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from) ||
            string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(password))
        {
            _logger.LogWarning("SMTP nije podešen — email za {Email} nije poslan. Poruka: {Message}", toEmail, message);
            return;
        }

        var displayName = _configuration["Smtp:DisplayName"] ?? "Optika Vizija";

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = true,
            DeliveryMethod = SmtpDeliveryMethod.Network
        };

        if (!string.IsNullOrWhiteSpace(user))
        {
            client.Credentials = new System.Net.NetworkCredential(user, password);
        }

        using var mail = new MailMessage
        {
            From = new MailAddress(from, displayName),
            Subject = subject,
            Body = message,
            IsBodyHtml = false
        };
        mail.To.Add(toEmail);

        _logger.LogInformation("Slanje emaila na {Email} preko {Host}:{Port}", toEmail, host, port);
        await client.SendMailAsync(mail);
        _logger.LogInformation("Email uspješno poslan na {Email}", toEmail);
    }
}
#pragma warning restore SYSLIB0013
