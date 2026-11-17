using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Controllers;
using TaskPilot.Domain.Projects.Access;

namespace TaskPilot.Api.Tests.Auth;

/// <summary>
/// U3 authorization parity: the contract (<c>Fixtures/openapi.bundled.json</c>, the JSON bundle of docs/api) declares an
/// <c>x-authz</c> level per operation; the controller action found by its route name must have exactly that effective level.
/// Anonymous = AllowAnonymous, Administrator = the AdminOnly policy, Authenticated and ProjectAccess = neither (the fallback
/// policy authenticates). ProjectAccess operations must also be covered by <see cref="ProjectAccessCoverage"/> or sit in
/// <see cref="PendingProjectAccess"/> with the task that will implement them.
/// </summary>
public class AuthorizationParityTests
{
    private const int ExpectedOperations = 64;

    /// <summary>
    /// ProjectAccess operations that still answer 501 and therefore have no service to guard yet, with the owner. When one is
    /// implemented its service must use <c>ProjectAccessGuard</c>; move its id to <see cref="ProjectAccessCoverage.Operations"/>
    /// and delete it here (the test below fails while an implemented action is still listed as pending).
    /// </summary>
    private static readonly Dictionary<string, string> PendingProjectAccess = new(StringComparer.Ordinal)
    {
        ["GetProject"] = "task 3.2 WS2",
        ["ListProjectAccess"] = "task 3.2 WS2",
        ["ListProjectMembers"] = "task 3.2 WS2",
        ["GetProjectRepository"] = "task 3.5",
        ["LinkProjectRepository"] = "task 3.5",
        ["UpdateProjectRepository"] = "task 3.5",
        ["UnlinkProjectRepository"] = "task 3.5",
        ["AddLink"] = "task 3.4",
        ["RemoveLink"] = "task 3.4",
        ["ListAttachments"] = "task 3.4",
        ["UploadAttachment"] = "task 3.4",
        ["DownloadAttachment"] = "task 3.4",
        ["ListRefinementRounds"] = "task 3.6",
        ["GetRefinementRound"] = "task 3.6",
        ["AnswerRefinementQuestion"] = "task 3.6",
        ["ConfirmRefinementScore"] = "task 3.6",
        ["QueueAnalystRun"] = "task 3.6",
        ["ListTaskAgentRuns"] = "task 3.7",
        ["GetAgentRun"] = "task 3.7",
        ["CancelAgentRun"] = "task 3.7",
        ["GetAgentRunProposal"] = "task 3.7",
        ["ApproveAgentRunProposal"] = "task 3.7",
        ["ListTaskCheckpoints"] = "task 3.7",
        ["AddTaskCheckpoint"] = "task 3.7",
        ["ListTaskSummaries"] = "task 3.7",
        ["AddTaskSummary"] = "task 3.7",
    };

    private static readonly HashSet<string> Levels = ["Anonymous", "Authenticated", "Administrator", "ProjectAccess"];

    private static Dictionary<string, string> ContractLevels()
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "openapi.bundled.json"));
        using var document = JsonDocument.Parse(stream);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (operation.Value.ValueKind == JsonValueKind.Object
                    && operation.Value.TryGetProperty("operationId", out var id)
                    && operation.Value.TryGetProperty("x-authz", out var authz))
                {
                    result.Add(id.GetString()!, authz.GetString()!);
                }
            }
        }

        return result;
    }

    private static Dictionary<string, MethodInfo> Actions()
    {
        var result = new Dictionary<string, MethodInfo>(StringComparer.Ordinal);
        var controllers = typeof(ApiControllerBase).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(ApiControllerBase).IsAssignableFrom(t));
        foreach (var controller in controllers)
        {
            foreach (var method in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                foreach (var http in method.GetCustomAttributes<HttpMethodAttribute>(inherit: true))
                {
                    if (http.Name is { } name)
                    {
                        result.Add(name, method);
                    }
                }
            }
        }

        return result;
    }

    // AllowAnonymous wins over any Authorize (action or controller), as in ASP.NET Core endpoint metadata.
    private static string EffectiveLevel(MethodInfo action)
    {
        var attributes = action.GetCustomAttributes(inherit: true).Concat(action.DeclaringType!.GetCustomAttributes(inherit: true)).ToList();
        if (attributes.OfType<AllowAnonymousAttribute>().Any())
        {
            return "Anonymous";
        }

        var authorize = attributes.OfType<AuthorizeAttribute>().ToList();
        if (authorize.Count == 0)
        {
            return "Authenticated";
        }

        return authorize.All(a => a.Policy == AuthPolicies.AdminOnly)
            ? "Administrator"
            : "Other: " + string.Join(", ", authorize.Select(a => $"[Authorize(Policy={a.Policy}, Roles={a.Roles})]"));
    }

    [Fact]
    public void TheContractDeclaresAnAuthorizationLevelForEveryOperation()
    {
        var contract = ContractLevels();

        Assert.Equal(ExpectedOperations, contract.Count);
        Assert.All(contract, pair => Assert.True(Levels.Contains(pair.Value), $"{pair.Key}: unknown x-authz '{pair.Value}'"));
    }

    [Fact]
    public void EveryOperationMatchesExactlyOneControllerActionByRouteName()
    {
        var contract = ContractLevels();
        var actions = Actions();

        var missing = contract.Keys.Except(actions.Keys).Order().ToList();
        var extra = actions.Keys.Except(contract.Keys).Order().ToList();

        Assert.True(missing.Count == 0, "Operations without a controller action (route Name): " + string.Join(", ", missing));
        Assert.True(extra.Count == 0, "Controller actions not in the contract: " + string.Join(", ", extra));
        Assert.Equal(ExpectedOperations, contract.Keys.Intersect(actions.Keys).Count());
    }

    [Fact]
    public void EveryActionsEffectiveLevelEqualsItsXAuthz()
    {
        var contract = ContractLevels();
        var actions = Actions();

        var mismatches = new List<string>();
        foreach (var (operationId, authz) in contract.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var expected = authz == "ProjectAccess" ? "Authenticated" : authz;
            var actual = EffectiveLevel(actions[operationId]);
            if (actual != expected)
            {
                mismatches.Add(
                    $"{operationId}: contract x-authz={authz} (needs {expected}), controller {actions[operationId].DeclaringType!.Name} has {actual}");
            }
        }

        Assert.True(mismatches.Count == 0, "Authorization parity broken:\n" + string.Join("\n", mismatches));
    }

    [Fact]
    public void TheContractHasTheKnownLevelCounts()
    {
        var counts = ContractLevels().GroupBy(p => p.Value).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal(17, counts["Administrator"]);
        Assert.Equal(3, counts["Anonymous"]);
        Assert.Equal(5, counts["Authenticated"]);
        Assert.Equal(39, counts["ProjectAccess"]);
    }

    [Fact]
    public void EveryProjectAccessOperationIsCoveredByTheGuardOrExplicitlyPending()
    {
        var projectAccess = ContractLevels().Where(p => p.Value == "ProjectAccess").Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var covered = ProjectAccessCoverage.Operations.Keys.ToHashSet(StringComparer.Ordinal);
        var pending = PendingProjectAccess.Keys.ToHashSet(StringComparer.Ordinal);

        var unlisted = projectAccess.Except(covered).Except(pending).Order().ToList();
        var both = covered.Intersect(pending).Order().ToList();
        var notProjectAccess = covered.Union(pending).Except(projectAccess).Order().ToList();

        Assert.True(unlisted.Count == 0, "ProjectAccess operations neither guard-covered nor pending: " + string.Join(", ", unlisted));
        Assert.True(both.Count == 0, "Operations both covered and pending: " + string.Join(", ", both));
        Assert.True(notProjectAccess.Count == 0, "Listed but not ProjectAccess in the contract: " + string.Join(", ", notProjectAccess));
    }

    [Fact]
    public void PendingOperationsAreStill501AndCoveredOnesAreImplemented()
    {
        var actions = Actions();

        var problems = new List<string>();
        foreach (var (operationId, owner) in PendingProjectAccess)
        {
            if (!ReturnsNotImplemented(actions[operationId]))
            {
                problems.Add($"{operationId} is implemented: move it from the pending list to ProjectAccessCoverage (owner: {owner})");
            }
        }

        foreach (var operationId in ProjectAccessCoverage.Operations.Keys)
        {
            if (ReturnsNotImplemented(actions[operationId]))
            {
                problems.Add($"{operationId} is guard-covered but still answers 501");
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    // Stubs are synchronous and answer NotImplementedYet(); implemented actions await a service (Task return type).
    private static bool ReturnsNotImplemented(MethodInfo action)
    {
        if (typeof(Task).IsAssignableFrom(action.ReturnType))
        {
            return false;
        }

        var controller = (ControllerBase)RuntimeHelpers.GetUninitializedObject(action.DeclaringType!);
        controller.ControllerContext = new ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() };
        var args = action.GetParameters()
            .Select(p => p.HasDefaultValue ? p.DefaultValue : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null)
            .ToArray();
        var result = action.Invoke(controller, args);
        var value = result?.GetType().GetProperty("Result")?.GetValue(result) ?? result;
        return value is ObjectResult { StatusCode: 501 };
    }
}
