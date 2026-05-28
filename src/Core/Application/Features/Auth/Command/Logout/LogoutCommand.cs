namespace Application.Features.Auth.Command.Logout;

using Domain.Shared.Results;
using MediatR;

public record LogoutCommand(string PlainToken) : IRequest<Result>;
