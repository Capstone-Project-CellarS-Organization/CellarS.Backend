using CellarS.Backend.Models;

namespace CellarS.Backend.Services;

public sealed class DevelopmentVerificationEmailSender(ILogger<DevelopmentVerificationEmailSender> logger)
    : IVerificationEmailSender
{
    public Task SendVerificationAsync(User user, string verificationUrl, CancellationToken cancellationToken)
    {
        logger.LogInformation("Development verification link for {Email}: {VerificationUrl}", user.Email, verificationUrl);
        return Task.CompletedTask;
    }
}
