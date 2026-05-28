namespace Application.Features.Auth.Command.ResendVerification;

using Application.Abstractions.Interfaces.Services;
using Domain.Shared.Results;
using MediatR;
using Microsoft.Extensions.Logging;

public class ResendVerificationCommandHandler(
    IAuthenticationService authService,
    IEmailService emailService,
    ILogger<ResendVerificationCommandHandler> logger)
    : IRequestHandler<ResendVerificationCommand, Result>
{
    public async Task<Result> Handle(ResendVerificationCommand command, CancellationToken cancellationToken)
    {
        var result = await authService.ResendVerificationEmailAsync(command.Email);

        if (result.IsFailure)
            return Result.Failure(result.Error);

        // Always return success from handler to prevent email enumeration,
        // but dispatch verification email in background if token was actually generated (i.e. not empty)
        if (!string.IsNullOrEmpty(result.Value))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await emailService.SendVerificationEmailAsync(
                        command.Email,
                        userName: command.Email,
                        verificationLink: $"[Verification Token: {result.Value}]");
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Failed to send verification email for {Email}", command.Email);
                }
            }, cancellationToken);
        }

        return Result.Success();
    }
}
