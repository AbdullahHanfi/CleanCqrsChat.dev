namespace Application.Features.Auth.Command.Login;

using Application.Abstractions.Interfaces.Services;
using Application.DTOs.Auth;
using Domain.Shared.Results;
using MediatR;

public class LoginCommandHandler(IAuthenticationService authService)
    : IRequestHandler<LoginCommand, Result<AuthDto>>
{
    public Task<Result<AuthDto>> Handle(LoginCommand command, CancellationToken cancellationToken)
        => authService.GetTokenAsync(command.Request);
}
