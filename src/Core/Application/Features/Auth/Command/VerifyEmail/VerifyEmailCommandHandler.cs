namespace Application.Features.Auth.Command.VerifyEmail;

using Application.Abstractions.Interfaces.Services;
using Domain.Shared.Results;
using MediatR;

public class VerifyEmailCommandHandler(IAuthenticationService authService)
    : IRequestHandler<VerifyEmailCommand, Result>
{
    public Task<Result> Handle(VerifyEmailCommand command, CancellationToken cancellationToken)
        => authService.VerifyEmailAsync(command.UserId, command.Token);
}
