using System.Net;
using System.Net.Mail;
using CellarS.Backend.Models;

namespace CellarS.Backend.Services;

public sealed class SmtpVerificationEmailSender(IConfiguration configuration) : IVerificationEmailSender
{
    public async Task SendVerificationAsync(User user, string verificationUrl, CancellationToken cancellationToken)
    {
        var host = configuration["Email:Smtp:Host"];
        var from = configuration["Email:From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
        {
            throw new InvalidOperationException("Configure Email:Smtp:Host and Email:From to send verification email.");
        }

        var port = configuration.GetValue<int?>("Email:Smtp:Port") ?? 587;
        using var message = new MailMessage(from, user.Email)
        {
            Subject = "Verify your CellarS email",
            Body = $"Hello {user.Name},\r\n\r\nVerify your email address to finish creating your CellarS account:\r\n{verificationUrl}\r\n\r\nThis link expires in {configuration.GetValue<int?>("Email:VerificationLifetimeHours") ?? 24} hours.",
            IsBodyHtml = false
        };
        using var client = new SmtpClient(host, port)
        {
            EnableSsl = configuration.GetValue<bool?>("Email:Smtp:EnableSsl") ?? true,
            UseDefaultCredentials = false
        };

        var username = configuration["Email:Smtp:Username"];
        var password = configuration["Email:Smtp:Password"];
        if (!string.IsNullOrWhiteSpace(username))
        {
            client.Credentials = new NetworkCredential(username, password);
        }

        await client.SendMailAsync(message, cancellationToken);
    }
}
