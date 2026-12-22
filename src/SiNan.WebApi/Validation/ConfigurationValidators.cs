using FluentValidation;
using SiNan.Domain.Configuration;
using SiNan.WebApi.Endpoints;

namespace SiNan.WebApi.Validation;

internal sealed class CreateApolloScopeRequestValidator : AbstractValidator<CreateApolloScopeRequest>
{
    public CreateApolloScopeRequestValidator()
    {
        RuleFor(request => request.AppId).NotEmpty().MaximumLength(128);
        RuleFor(request => request.Environment).NotEmpty().MaximumLength(64);
        RuleFor(request => request.Cluster).MaximumLength(64);
        RuleFor(request => request.Namespace).NotEmpty().MaximumLength(128);
        RuleFor(request => request.Format).IsInEnum();
    }
}

internal sealed class CreateNacosScopeRequestValidator : AbstractValidator<CreateNacosScopeRequest>
{
    public CreateNacosScopeRequestValidator()
    {
        RuleFor(request => request.DataId).NotEmpty().MaximumLength(255);
        RuleFor(request => request.NamespaceId).MaximumLength(128);
        RuleFor(request => request.Group).MaximumLength(128);
        RuleFor(request => request.Format).IsInEnum();
    }
}

internal sealed class UpsertItemRequestValidator : AbstractValidator<UpsertItemRequest>
{
    public UpsertItemRequestValidator()
    {
        // An empty value is legitimate configuration, so only null is rejected.
        RuleFor(request => request.Value).NotNull();
        RuleFor(request => request.Type).IsInEnum();
        RuleFor(request => request.Comment).MaximumLength(512);
    }
}

internal sealed class SetContentRequestValidator : AbstractValidator<SetContentRequest>
{
    public SetContentRequestValidator() =>
        RuleFor(request => request.Content).NotNull();
}

internal sealed class PublishRequestValidator : AbstractValidator<PublishRequest>
{
    public PublishRequestValidator()
    {
        RuleFor(request => request.Name).MaximumLength(128);
        RuleFor(request => request.Comment).MaximumLength(1024);
        RuleFor(request => request.BranchName).MaximumLength(128);
    }
}

internal sealed class RollbackRequestValidator : AbstractValidator<RollbackRequest>
{
    public RollbackRequestValidator()
    {
        RuleFor(request => request.TargetVersion).GreaterThanOrEqualTo(1);
        RuleFor(request => request.Comment).MaximumLength(1024);
    }
}

internal sealed class GrayRuleRequestValidator : AbstractValidator<GrayRuleRequest>
{
    public GrayRuleRequestValidator()
    {
        RuleFor(request => request.BranchName).NotEmpty().MaximumLength(128);
        RuleFor(request => request.Rules).NotNull();
        RuleForEach(request => request.Rules).ChildRules(rule =>
        {
            rule.RuleFor(item => item.ClientAppId).NotEmpty().MaximumLength(128);
            rule.RuleFor(item => item.ClientIpList).NotNull();
            rule.RuleFor(item => item.ClientLabelList).NotNull();
        });
    }
}

internal sealed class UpdateGrayRuleRequestValidator : AbstractValidator<UpdateGrayRuleRequest>
{
    public UpdateGrayRuleRequestValidator()
    {
        RuleFor(request => request.Rules).NotNull();
        RuleForEach(request => request.Rules).ChildRules(rule =>
        {
            rule.RuleFor(item => item.ClientAppId).NotEmpty().MaximumLength(128);
            rule.RuleFor(item => item.ClientIpList).NotNull();
            rule.RuleFor(item => item.ClientLabelList).NotNull();
        });
    }
}
