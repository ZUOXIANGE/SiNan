using FluentValidation;
using SiNan.Domain.Governance;
using SiNan.WebApi.Endpoints;

namespace SiNan.WebApi.Validation;

internal sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator()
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

internal sealed class SetUserRolesRequestValidator : AbstractValidator<SetUserRolesRequest>
{
    public SetUserRolesRequestValidator() =>
        RuleFor(request => request.RoleIds).NotNull();
}

internal sealed class CreateRoleRequestValidator : AbstractValidator<CreateRoleRequest>
{
    public CreateRoleRequestValidator()
    {
        RuleFor(request => request.Name).NotEmpty().MinimumLength(2).MaximumLength(64);
        RuleFor(request => request.Description).MaximumLength(512);
        RuleFor(request => request.Permissions).NotNull();
    }
}

internal sealed class GrantRolePermissionsRequestValidator : AbstractValidator<GrantRolePermissionsRequest>
{
    public GrantRolePermissionsRequestValidator() =>
        RuleFor(request => request.Permissions).NotNull();
}

internal sealed class CreateAccessKeyRequestValidator : AbstractValidator<CreateAccessKeyRequest>
{
    public CreateAccessKeyRequestValidator() =>
        RuleFor(request => request.Description).NotEmpty().MaximumLength(256);
}

internal sealed class CreateGrantRequestValidator : AbstractValidator<CreateGrantRequest>
{
    public CreateGrantRequestValidator()
    {
        RuleFor(request => request.SubjectId).NotEmpty();
        RuleFor(request => request.ResourceId).NotEmpty().MaximumLength(256);
        RuleFor(request => request.Actions)
            .NotEqual(GrantAction.None)
            .WithMessage("At least one action must be granted.");
    }
}
