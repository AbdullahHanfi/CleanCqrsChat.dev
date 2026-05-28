namespace Application.Features.Auth.Command.Logout;

using Application.Abstractions.Interfaces.Services;
using Domain.Shared.Results;
using MediatR;

public class LogoutCommandHandler(IAuthenticationService authService)
    : IRequestHandler<LogoutCommand, Result>
{
    public Task<Result> Handle(LogoutCommand command, CancellationToken cancellationToken)
        => authService.RevokeTokenAsync(command.PlainToken);
}
