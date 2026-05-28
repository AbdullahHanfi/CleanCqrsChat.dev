namespace Application.Features.Auth.Command.RefreshToken;

using Application.Abstractions.Interfaces.Services;
using Application.DTOs.Auth;
using Domain.Shared.Results;
using MediatR;

public class RefreshTokenCommandHandler(IAuthenticationService authService)
    : IRequestHandler<RefreshTokenCommand, Result<AuthDto>>
{
    public Task<Result<AuthDto>> Handle(RefreshTokenCommand command, CancellationToken cancellationToken)
        => authService.RefreshTokenAsync(command.PlainToken);
}
