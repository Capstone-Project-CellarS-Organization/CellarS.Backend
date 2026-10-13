using CellarS.Backend.Models;

namespace CellarS.Backend.Services;

public interface IVerificationEmailSender
{
    Task SendVerificationAsync(User user, string verificationUrl, CancellationToken cancellationToken);
}
