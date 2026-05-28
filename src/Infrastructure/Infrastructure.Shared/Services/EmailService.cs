namespace Infrastructure.Shared.Services;

using Application.Abstractions.Interfaces.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

/// <summary>
/// Sends transactional emails via SMTP (MailKit). For now uses a simple SmtpClient wrapper.
/// Replace the body with MailKit's MimeMessage for production.
/// </summary>
public class EmailService(IConfiguration configuration, ILogger<EmailService> logger) : IEmailService
{
    public async Task SendVerificationEmailAsync(string toEmail, string userName, string verificationLink)
    {
        // TODO: Replace with MailKit MimeMessage send when SMTP is configured.
        // For now, log the link so registration can be tested end-to-end without a mail server.
        logger.LogInformation(
            "Verification email for {Email}: {Link}",
            toEmail, verificationLink);

        await Task.CompletedTask;
    }
}
