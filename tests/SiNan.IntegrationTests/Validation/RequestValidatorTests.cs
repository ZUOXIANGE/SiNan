using SiNan.Domain.Configuration;
using SiNan.Domain.Governance;
using SiNan.WebApi.Endpoints;
using SiNan.WebApi.Validation;
using Xunit;

namespace SiNan.IntegrationTests.Validation;

/// <summary>
/// Request validation rules (design document 12.1). Invalid input must be
/// rejected before it reaches the domain, and legitimate edge cases such as an
/// empty configuration value must stay valid.
/// </summary>
public class RequestValidatorTests
{
    [Fact]
    public void Bootstrap_rejects_a_short_username_and_a_short_password()
    {
        var validator = new BootstrapRequestValidator();

        var shortUsername = validator.Validate(new BootstrapRequest("ab", "Root#Password1", null, null));
        Assert.False(shortUsername.IsValid);
        Assert.Contains(shortUsername.Errors, error => error.PropertyName == "Username");

        var shortPassword = validator.Validate(new BootstrapRequest("root", "short", null, null));
        Assert.False(shortPassword.IsValid);
        Assert.Contains(shortPassword.Errors, error => error.PropertyName == "Password");
    }

    [Fact]
    public void Bootstrap_rejects_a_malformed_email_but_accepts_none()
    {
        var validator = new BootstrapRequestValidator();

        Assert.False(validator.Validate(new BootstrapRequest("root", "Root#Password1", null, "not-an-email")).IsValid);
        Assert.True(validator.Validate(new BootstrapRequest("root", "Root#Password1", null, null)).IsValid);
        Assert.True(validator.Validate(new BootstrapRequest("root", "Root#Password1", "Root", "root@example.com")).IsValid);
    }

    [Fact]
    public void Login_requires_both_fields()
    {
        var validator = new LoginRequestValidator();

        Assert.False(validator.Validate(new LoginRequest(string.Empty, "secret")).IsValid);
        Assert.False(validator.Validate(new LoginRequest("root", string.Empty)).IsValid);
        Assert.True(validator.Validate(new LoginRequest("root", "secret")).IsValid);
    }

    [Fact]
    public void A_grant_without_an_action_is_rejected()
    {
        var validator = new CreateGrantRequestValidator();

        var none = validator.Validate(new CreateGrantRequest(
            GrantSubjectType.User,
            Guid.NewGuid(),
            ResourceType.Namespace,
            "public",
            GrantAction.None));

        Assert.False(none.IsValid);
        Assert.Contains(none.Errors, error => error.PropertyName == "Actions");

        var view = validator.Validate(new CreateGrantRequest(
            GrantSubjectType.User,
            Guid.NewGuid(),
            ResourceType.Namespace,
            "public",
            GrantAction.View));

        Assert.True(view.IsValid);
    }

    [Fact]
    public void An_empty_configuration_value_is_valid_but_a_missing_one_is_not()
    {
        var validator = new UpsertItemRequestValidator();

        Assert.True(validator.Validate(new UpsertItemRequest(string.Empty, ConfigItemType.String, null)).IsValid);
        Assert.False(validator.Validate(new UpsertItemRequest(null!, ConfigItemType.String, null)).IsValid);
    }

    [Fact]
    public void A_rollback_needs_a_positive_target_version()
    {
        var validator = new RollbackRequestValidator();

        Assert.False(validator.Validate(new RollbackRequest(0, null)).IsValid);
        Assert.True(validator.Validate(new RollbackRequest(1, "back to the first release")).IsValid);
    }

    [Fact]
    public void An_instance_needs_a_valid_address_a_valid_port_and_a_non_negative_weight()
    {
        var validator = new RegisterInstanceBodyValidator();

        Assert.False(validator.Validate(new RegisterInstanceBody("not-an-ip", 8080)).IsValid);
        Assert.False(validator.Validate(new RegisterInstanceBody("127.0.0.1", 0)).IsValid);
        Assert.False(validator.Validate(new RegisterInstanceBody("127.0.0.1", 70000)).IsValid);
        Assert.False(validator.Validate(new RegisterInstanceBody("127.0.0.1", 8080, Weight: -1)).IsValid);
        Assert.True(validator.Validate(new RegisterInstanceBody("127.0.0.1", 8080, Weight: 1.0)).IsValid);
    }

    [Fact]
    public void An_approval_payload_must_be_a_json_object()
    {
        var validator = new CreateApprovalRequestValidator();

        Assert.False(validator.Validate(new CreateApprovalRequest(
            ApprovalOperation.PublishConfig,
            ResourceType.App,
            "orders",
            "not json",
            null)).IsValid);

        Assert.False(validator.Validate(new CreateApprovalRequest(
            ApprovalOperation.PublishConfig,
            ResourceType.App,
            "orders",
            "[1,2,3]",
            null)).IsValid);

        Assert.True(validator.Validate(new CreateApprovalRequest(
            ApprovalOperation.PublishConfig,
            ResourceType.App,
            "orders",
            "{\"scopeId\":\"00000000-0000-0000-0000-000000000000\"}",
            "because")).IsValid);
    }

    [Fact]
    public void An_assistant_question_must_not_be_empty()
    {
        var validator = new AssistantQuestionValidator();

        Assert.False(validator.Validate(new AssistantQuestion(string.Empty)).IsValid);
        Assert.True(validator.Validate(new AssistantQuestion("which scopes were never published?")).IsValid);
    }
}
