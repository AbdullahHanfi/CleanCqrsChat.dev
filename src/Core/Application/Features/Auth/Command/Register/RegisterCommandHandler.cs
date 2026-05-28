namespace Application.Features.Auth.Command.Register;

using Application.Abstractions.Interfaces.Services;
using Application.DTOs.Auth;
using Domain.Shared.Results;
using MediatR;
using Microsoft.Extensions.Logging;

public class RegisterCommandHandler(
    IAuthenticationService authService,
    IEmailService emailService,
    ILogger<RegisterCommandHandler> logger) : IRequestHandler<RegisterCommand, Result<AuthDto>>
{
    public async Task<Result<AuthDto>> Handle(RegisterCommand command, CancellationToken cancellationToken)
    {
        var result = await authService.RegisterAsync(command.Request);

        if (result.IsFailure)
            return result;

        try
        {
            // Generate a verification token via the resend flow (reuses same logic)
            var resendResult = await authService.ResendVerificationEmailAsync(command.Request.Email);
            if (resendResult.IsSuccess)
            {
                await emailService.SendVerificationEmailAsync(
                    command.Request.Email,
                    command.Request.UserName,
                    verificationLink: $"[Verification Token: {resendResult.Value}]");
            }
            else
            {
                logger.LogError("Failed to generate verification token for registered user: {Message}", resendResult.Error.Message);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send verification email for {Email}", command.Request.Email);
        }

        return result;
    }
}
