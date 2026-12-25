using System.Net;
using FluentValidation;
using SiNan.Domain.Governance;
using SiNan.WebApi.Endpoints;

namespace SiNan.WebApi.Validation;

internal sealed class CreateServiceRequestValidator : AbstractValidator<CreateServiceRequest>
{
    public CreateServiceRequestValidator()
    {
        RuleFor(request => request.ServiceName).NotEmpty().MaximumLength(128);
        RuleFor(request => request.NamespaceId).MaximumLength(128);
        RuleFor(request => request.GroupName).MaximumLength(128);
    }
}

internal sealed class RegisterInstanceBodyValidator : AbstractValidator<RegisterInstanceBody>
{
    public RegisterInstanceBodyValidator()
    {
        RuleFor(request => request.Ip)
            .NotEmpty()
            .Must(BeAnIpAddress)
            .WithMessage("The instance address must be a valid IP address.");

        RuleFor(request => request.Port).InclusiveBetween(1, 65535);
        RuleFor(request => request.Weight).GreaterThanOrEqualTo(0);
        RuleFor(request => request.ClusterName).MaximumLength(128);
    }

    internal static bool BeAnIpAddress(string? value) =>
        !string.IsNullOrWhiteSpace(value) && IPAddress.TryParse(value, out _);
}

internal sealed class UpdateInstanceBodyValidator : AbstractValidator<UpdateInstanceBody>
{
    public UpdateInstanceBodyValidator()
    {
        RuleFor(request => request.Ip)
            .NotEmpty()
            .Must(RegisterInstanceBodyValidator.BeAnIpAddress)
            .WithMessage("The instance address must be a valid IP address.");

        RuleFor(request => request.Port).InclusiveBetween(1, 65535);
        RuleFor(request => request.Weight).GreaterThanOrEqualTo(0);
        RuleFor(request => request.ClusterName).MaximumLength(128);
    }
}

internal sealed class CreateApprovalRequestValidator : AbstractValidator<CreateApprovalRequest>
{
    public CreateApprovalRequestValidator()
    {
        RuleFor(request => request.Operation).IsInEnum();
        RuleFor(request => request.ResourceType).IsInEnum();
        RuleFor(request => request.ResourceId).NotEmpty().MaximumLength(256);

        RuleFor(request => request.PayloadJson)
            .NotEmpty()
            .Must(BeJson)
            .WithMessage("The payload must be a JSON object.");

        RuleFor(request => request.Reason).MaximumLength(1024);
        RuleFor(request => request.RequiredApprovals)
            .InclusiveBetween(
                SiNan.Domain.Governance.ApprovalRequest.MinRequiredApprovals,
                SiNan.Domain.Governance.ApprovalRequest.MaxRequiredApprovals);
    }

    private static bool BeJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(value);
            return document.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }
}

internal sealed class DecideApprovalRequestValidator : AbstractValidator<DecideApprovalRequest>
{
    public DecideApprovalRequestValidator() =>
        RuleFor(request => request.Comment).MaximumLength(1024);
}

internal sealed class AssistantQuestionValidator : AbstractValidator<AssistantQuestion>
{
    public AssistantQuestionValidator() =>
        RuleFor(request => request.Question).NotEmpty().MaximumLength(2000);
}
