namespace Application.Features.Auth.Command.Register;

using Application.DTOs.Auth;
using Application.Request.Auth;
using Domain.Shared.Results;
using MediatR;

public record RegisterCommand(RegisterRequest Request) : IRequest<Result<AuthDto>>;
