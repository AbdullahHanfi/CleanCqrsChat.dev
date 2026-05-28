namespace Application.Features.Auth.Command.ResendVerification;

using Domain.Shared.Results;
using MediatR;

public record ResendVerificationCommand(string Email) : IRequest<Result>;
