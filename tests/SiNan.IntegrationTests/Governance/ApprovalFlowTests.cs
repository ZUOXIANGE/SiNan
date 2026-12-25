using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Governance;

/// <summary>
/// Approval flow: creating a request changes nothing, only a second person may
/// approve, and an approval executes the operation exactly once.
/// </summary>
public class ApprovalFlowTests(PostgresIdentityFactory factory) : IClassFixture<PostgresIdentityFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [RequiresPostgresFact]
    public async Task Approvals_require_a_second_person_and_execute_once()
    {
        using var requester = factory.CreateClient();
        var requesterToken = await BootstrapAndLoginAsync(requester, "root", "Root#Password1");
        requester.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", requesterToken);

        // A second administrator acts as the approver.
        var approver = await CreateUserAsync(requester, "approver1", "Approver#Password1");
        var approverToken = await LoginAsync(requester, "approver1", "Approver#Password1");

        using var approverClient = factory.CreateClient();
        approverClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", approverToken);

        // A scope with a draft item, but no release yet.
        var scope = await requester.PostAsJsonAsync(
            "/api/v1/config/scopes/apollo",
            new
            {
                appId = "approval-app",
                environment = "DEV",
                cluster = "default",
                @namespace = "application",
                format = "Properties"
            });
        Assert.Equal(HttpStatusCode.Created, scope.StatusCode);

        using var scopeDocument = JsonDocument.Parse(await scope.Content.ReadAsStringAsync());
        var scopeId = scopeDocument.RootElement.GetProperty("scopeId").GetGuid();

        var item = await requester.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/items/mode",
            new { value = "approved", type = "String", comment = "test" });
        Assert.True(item.IsSuccessStatusCode, await item.Content.ReadAsStringAsync());

        // 1) The requester asks for a publish; nothing is published yet.
        var create = await requester.PostAsJsonAsync(
            "/api/v1/approvals",
            new
            {
                operation = "PublishConfig",
                resourceType = "App",
                resourceId = "approval-app",
                payloadJson = JsonSerializer.Serialize(new { scopeId, name = "approved release", comment = "test" }, Json),
                reason = "change the mode"
            });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        using var createdDocument = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var approvalId = createdDocument.RootElement.GetProperty("approvalId").GetGuid();

        var beforeApproval = await requester.GetAsync($"/api/v1/config/scopes/{scopeId}/releases/latest");
        Assert.Equal(HttpStatusCode.NotFound, beforeApproval.StatusCode);

        // 2) The requester may not approve their own request.
        var selfApprove = await requester.PostAsJsonAsync(
            $"/api/v1/approvals/{approvalId}/approve",
            new { comment = "self" });
        Assert.Equal(HttpStatusCode.Conflict, selfApprove.StatusCode);

        // 3) A second person approves; the publish runs exactly once.
        var approve = await approverClient.PostAsJsonAsync(
            $"/api/v1/approvals/{approvalId}/approve",
            new { comment = "looks good" });
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);

        using var approvedDocument = JsonDocument.Parse(await approve.Content.ReadAsStringAsync());
        Assert.Equal("Executed", approvedDocument.RootElement.GetProperty("status").GetString());

        var release = await requester.GetFromJsonAsync<JsonElement>($"/api/v1/config/scopes/{scopeId}/releases/latest", Json);
        Assert.Equal(1, release.GetProperty("version").GetInt64());
        Assert.Equal("approved release", release.GetProperty("name").GetString());

        // 4) A decided request cannot be decided again.
        var secondApprove = await approverClient.PostAsJsonAsync(
            $"/api/v1/approvals/{approvalId}/approve",
            new { comment = "again" });
        Assert.Equal(HttpStatusCode.Conflict, secondApprove.StatusCode);

        // 5) A rejected request never executes.
        var rejected = await requester.PostAsJsonAsync(
            "/api/v1/approvals",
            new
            {
                operation = "PublishConfig",
                resourceType = "App",
                resourceId = "approval-app",
                payloadJson = JsonSerializer.Serialize(new { scopeId, name = "never", comment = "test" }, Json),
                reason = "should be rejected"
            });
        Assert.Equal(HttpStatusCode.Created, rejected.StatusCode);

        using var rejectedDocument = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
        var rejectedId = rejectedDocument.RootElement.GetProperty("approvalId").GetGuid();

        var reject = await approverClient.PostAsJsonAsync(
            $"/api/v1/approvals/{rejectedId}/reject",
            new { comment = "not now" });
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);

        using var rejectResult = JsonDocument.Parse(await reject.Content.ReadAsStringAsync());
        Assert.Equal("Rejected", rejectResult.RootElement.GetProperty("status").GetString());

        var afterReject = await requester.GetFromJsonAsync<JsonElement>($"/api/v1/config/scopes/{scopeId}/releases/latest", Json);
        Assert.Equal(1, afterReject.GetProperty("version").GetInt64());

        // 6) A caller without governance:view may not list approvals.
        var viewer = await CreateUserAsync(requester, "viewer-approval", "Viewer#Password1", "auditor");
        var viewerToken = await LoginAsync(requester, "viewer-approval", "Viewer#Password1");

        using var viewerClient = factory.CreateClient();
        viewerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewerToken);

        var viewerList = await viewerClient.GetAsync("/api/v1/approvals");
        Assert.Equal(HttpStatusCode.Forbidden, viewerList.StatusCode);

        // 7) Anonymous access is rejected.
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/approvals")).StatusCode);

        Assert.NotEqual(Guid.Empty, approver);
        Assert.NotEqual(Guid.Empty, viewer);
    }

    [RequiresPostgresFact]
    public async Task Multi_step_approval_requires_two_distinct_approvers_before_executing()
    {
        var suffix = Guid.NewGuid().ToString("n")[..8];
        using var requester = factory.CreateClient();
        var rootToken = await BootstrapAndLoginAsync(requester, "root", "Root#Password1");
        requester.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rootToken);

        var first = await CreateUserAsync(requester, $"approver-a-{suffix}", "ApproverA#1");
        var second = await CreateUserAsync(requester, $"approver-b-{suffix}", "ApproverB#1");

        using var firstClient = factory.CreateClient();
        firstClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await LoginAsync(requester, $"approver-a-{suffix}", "ApproverA#1"));

        using var secondClient = factory.CreateClient();
        secondClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await LoginAsync(requester, $"approver-b-{suffix}", "ApproverB#1"));

        var scope = await requester.PostAsJsonAsync(
            "/api/v1/config/scopes/apollo",
            new
            {
                appId = $"multi-approval-{suffix}",
                environment = "DEV",
                cluster = "default",
                @namespace = "application",
                format = "Properties"
            });
        Assert.Equal(HttpStatusCode.Created, scope.StatusCode);
        using var scopeDocument = JsonDocument.Parse(await scope.Content.ReadAsStringAsync());
        var scopeId = scopeDocument.RootElement.GetProperty("scopeId").GetGuid();

        await requester.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/items/mode",
            new { value = "two-step", type = "String", comment = "test" });

        var invalid = await requester.PostAsJsonAsync(
            "/api/v1/approvals",
            new
            {
                operation = "PublishConfig",
                resourceType = "App",
                resourceId = $"multi-approval-{suffix}",
                payloadJson = JsonSerializer.Serialize(new { scopeId, name = "invalid", comment = "test" }, Json),
                reason = "invalid threshold",
                requiredApprovals = 6
            });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var create = await requester.PostAsJsonAsync(
            "/api/v1/approvals",
            new
            {
                operation = "PublishConfig",
                resourceType = "App",
                resourceId = $"multi-approval-{suffix}",
                payloadJson = JsonSerializer.Serialize(new { scopeId, name = "two-step release", comment = "test" }, Json),
                reason = "two approvers required",
                requiredApprovals = 2
            });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var createdDocument = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var approvalId = createdDocument.RootElement.GetProperty("approvalId").GetGuid();

        var firstDecision = await firstClient.PostAsJsonAsync(
            $"/api/v1/approvals/{approvalId}/approve",
            new { comment = "first" });
        Assert.Equal(HttpStatusCode.OK, firstDecision.StatusCode);
        using var firstDocument = JsonDocument.Parse(await firstDecision.Content.ReadAsStringAsync());
        Assert.Equal("Pending", firstDocument.RootElement.GetProperty("status").GetString());
        Assert.Equal(2, firstDocument.RootElement.GetProperty("requiredApprovals").GetInt32());
        Assert.Equal(1, firstDocument.RootElement.GetProperty("decisions").GetArrayLength());

        // Nothing is published after the first approval.
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await requester.GetAsync($"/api/v1/config/scopes/{scopeId}/releases/latest")).StatusCode);

        // The same approver cannot decide twice.
        var duplicate = await firstClient.PostAsJsonAsync(
            $"/api/v1/approvals/{approvalId}/approve",
            new { comment = "duplicate" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var secondDecision = await secondClient.PostAsJsonAsync(
            $"/api/v1/approvals/{approvalId}/approve",
            new { comment = "second" });
        Assert.Equal(HttpStatusCode.OK, secondDecision.StatusCode);
        using var secondDocument = JsonDocument.Parse(await secondDecision.Content.ReadAsStringAsync());
        Assert.Equal("Executed", secondDocument.RootElement.GetProperty("status").GetString());
        Assert.Equal(2, secondDocument.RootElement.GetProperty("decisions").GetArrayLength());

        var release = await requester.GetFromJsonAsync<JsonElement>($"/api/v1/config/scopes/{scopeId}/releases/latest", Json);
        Assert.Equal("two-step release", release.GetProperty("name").GetString());

        Assert.NotEqual(Guid.Empty, first);
        Assert.NotEqual(Guid.Empty, second);
    }

    private static async Task<string> BootstrapAndLoginAsync(HttpClient client, string username, string password)
    {
        var bootstrap = await client.PostAsJsonAsync(
            "/api/v1/auth/bootstrap",
            new { username, password, displayName = username });
        Assert.True(
            bootstrap.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict,
            $"unexpected bootstrap status {bootstrap.StatusCode}");

        return await LoginAsync(client, username, password);
    }

    private static async Task<string> LoginAsync(HttpClient client, string username, string password)
    {
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("accessToken").GetString()!;
    }

    /// <summary>Creates a user and assigns the given system role.</summary>
    private static async Task<Guid> CreateUserAsync(
        HttpClient admin,
        string username,
        string password,
        string roleName = "super-admin")
    {
        var response = await admin.PostAsJsonAsync(
            "/api/v1/users",
            new { username, password, displayName = username });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var userId = document.RootElement.GetProperty("userId").GetGuid();

        var roles = await admin.GetFromJsonAsync<JsonElement>("/api/v1/roles", Json);
        var roleId = roles
            .EnumerateArray()
            .First(role => role.GetProperty("name").GetString() == roleName)
            .GetProperty("id")
            .GetGuid();

        var assign = await admin.PutAsJsonAsync($"/api/v1/users/{userId}/roles", new { roleIds = new[] { roleId } });
        Assert.Equal(HttpStatusCode.NoContent, assign.StatusCode);

        return userId;
    }
}
