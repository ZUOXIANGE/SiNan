using FluentValidation;
using SiNan.WebApi.Endpoints;

namespace SiNan.WebApi.Validation;

internal sealed class BootstrapRequestValidator : AbstractValidator<BootstrapRequest>
{
    public BootstrapRequestValidator()
    {
        RuleFor(request => request.Username).NotEmpty().MinimumLength(3).MaximumLength(64);
        RuleFor(request => request.Password).NotEmpty().MinimumLength(8).MaximumLength(128);
        RuleFor(request => request.DisplayName).MaximumLength(128);
        RuleFor(request => request.Email)
            .MaximumLength(256)
            .EmailAddress()
            .When(request => !string.IsNullOrWhiteSpace(request.Email));
    }
}

internal sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(request => request.Username).NotEmpty().MaximumLength(64);
        RuleFor(request => request.Password).NotEmpty().MaximumLength(128);
    }
}
