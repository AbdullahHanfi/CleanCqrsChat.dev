global using MediatR;
global using Microsoft.Extensions.DependencyInjection;
global using System.Reflection;
global using FluentValidation;
global using Domain.Shared.Results;
global using Application.DTOs.Auth;
global using Application.Features.Users.Register;
global using Microsoft.Extensions.Logging;
global using Microsoft.AspNetCore.Http;
global using Application.Request.Auth;
global using Application.Features.Auth.Command.Register;
global using Application.Features.Auth.Command.Login;
global using Application.Features.Auth.Command.RefreshToken;
global using Application.Features.Auth.Command.Logout;
global using Application.Features.Auth.Command.VerifyEmail;
global using Application.Features.Auth.Command.ResendVerification;

