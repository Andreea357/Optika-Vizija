#pragma warning disable SYSLIB0013 // SmtpClient je zastario, ali je dovoljan za potvrdu emaila u ovoj aplikaciji.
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

    public EmailSender(IConfiguration configuration, ILogger<EmailSender> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task SendAsync(string toEmail, string subject, string message)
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
