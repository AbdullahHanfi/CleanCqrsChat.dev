namespace Application.Features.Auth.Command.Login;

using Application.DTOs.Auth;
using Application.Request.Auth;
using Domain.Shared.Results;
using MediatR;

public record LoginCommand(TokenRequest Request) : IRequest<Result<AuthDto>>;
