namespace Application.Features.Auth.Command.RefreshToken;

using Application.DTOs.Auth;
using Domain.Shared.Results;
using MediatR;

public record RefreshTokenCommand(string PlainToken) : IRequest<Result<AuthDto>>;
