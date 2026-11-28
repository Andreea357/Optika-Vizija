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
        var host = _configuration["Smtp:Host"] ?? Environment.GetEnvironmentVariable("Smtp__Host");
        var from = _configuration["Smtp:From"] ?? Environment.GetEnvironmentVariable("Smtp__From");

        var portValue = _configuration["Smtp:Port"] ?? Environment.GetEnvironmentVariable("Smtp__Port");
        var port = int.TryParse(portValue, out var parsed) ? parsed : 587;
        var user = _configuration["Smtp:User"] ?? Environment.GetEnvironmentVariable("Smtp__User");
        var password = _configuration["Smtp:Password"] ?? Environment.GetEnvironmentVariable("Smtp__Password");

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from) ||
            string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(password))
        {
            static string Mask(string? value) => string.IsNullOrWhiteSpace(value) ? "PRAZNO" : $"postavljeno({value.Length})";

            _logger.LogWarning(
                "SMTP nije podešen — email za {Email} nije poslan. " +
                "Stanje: Host={Host}, From={From}, User={User}, Password={Password}. Poruka: {Message}",
                toEmail, Mask(host), Mask(from), Mask(user), Mask(password), message);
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

        await client.SendMailAsync(mail);
    }
}
#pragma warning restore SYSLIB0013
