namespace Application.Features.Auth.Command.VerifyEmail;

using Domain.Shared.Results;
using MediatR;

public record VerifyEmailCommand(Guid UserId, string Token) : IRequest<Result>;
