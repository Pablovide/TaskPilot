using System.Reflection;

namespace TaskPilot.Domain.Tests.Common.Conventions;

public class DependencyConventionTests
{
    private const string AllowedPackage = "Microsoft.Extensions.DependencyInjection.Abstractions";
    private const string ContractsAssembly = "TaskPilot.Domain.Contracts";
    private const string TaskCommandsNamespace = "TaskPilot.Domain.Tasks.Commands";
    private const string ProjectAccessNamespace = "TaskPilot.Domain.Projects.Access";
    private const string TaskActivityNamespace = "TaskPilot.Domain.Tasks.Activity";
    private const string AgentRuntimeAbstractionsNamespace = "TaskPilot.Domain.Agents.Runtime.Abstractions";
    private const string AgentRuntimeNamespace = "TaskPilot.Domain.Agents.Runtime";
    private const string AnalystNamespace = "TaskPilot.Domain.Agents.Analyst";
    private const string PipelineNamespace = "TaskPilot.Domain.Agents.Pipeline";
    private const string AgentRunsServicesNamespace = "TaskPilot.Domain.Agents.Runs";
    private const string AgentRefinementServicesNamespace = "TaskPilot.Domain.Agents.Refinement";

    private const BindingFlags AllMembers =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static IEnumerable<string> Foreign(System.Reflection.Assembly assembly, params string[] allowed) =>
        assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(name => !allowed.Contains(name) && name != "netstandard" && name != "mscorlib"
                && !name.StartsWith("System", StringComparison.Ordinal));

    [Fact]
    public void DomainContractsReferenceOnlyTheBcl()
    {
        Assert.Empty(Foreign(DomainAssembly.Assembly));
    }

    [Fact]
    public void DomainImplReferencesOnlyContractsAndDependencyInjectionAbstractions()
    {
        Assert.Empty(Foreign(DomainAssembly.ImplAssembly, AllowedPackage, ContractsAssembly));
    }

    [Fact]
    public void NoDomainAssemblyReferencesAnLlmSdk()
    {
        // O2 (task 3.5a): Microsoft.Extensions.AI and OllamaSharp stay in Infrastructure.Impl; the ports are SDK neutral.
        var sdkPrefixes = new[] { "Microsoft.Extensions.AI", "OllamaSharp" };

        var offenders = DomainAssembly.Assemblies
            .SelectMany(assembly => assembly.GetReferencedAssemblies().Select(reference => $"{assembly.GetName().Name} -> {reference.Name}"))
            .Where(edge => sdkPrefixes.Any(prefix => edge.Split(" -> ")[1].StartsWith(prefix, StringComparison.Ordinal)));

        Assert.Empty(offenders);
    }

    [Fact]
    public void NoDomainProjectReferencesLibGit2Sharp()
    {
        // G13 (task 3.5b): LibGit2Sharp stays in Infrastructure.Impl. The lock files also catch a package that is referenced
        // but not used yet, which the compiled assembly would not show.
        const string library = "LibGit2Sharp";

        Assert.DoesNotContain(
            DomainAssembly.Assemblies.SelectMany(assembly => assembly.GetReferencedAssemblies()),
            reference => reference.Name!.StartsWith(library, StringComparison.Ordinal));

        foreach (var project in new[] { ContractsAssembly, "TaskPilot.Domain.Impl" })
        {
            foreach (var file in new[] { project + ".csproj", "packages.lock.json" })
            {
                Assert.DoesNotContain(library, File.ReadAllText(SourceFile(project, file)), StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    private static string SourceFile(string project, string file)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, project, file);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException($"{project}/{file} not found above the test output.");
    }

    [Fact]
    public void InfrastructureContractsReferenceOnlyTheBclAndDomainContracts()
    {
        var infrastructureContracts = typeof(TaskPilot.Infrastructure.Health.IDependencyProbe).Assembly;

        Assert.Empty(Foreign(infrastructureContracts, ContractsAssembly));
    }

    [Fact]
    public void ModulesDependOnlyOnThemselvesAndCommon()
    {
        var violations = new List<string>();

        // DECISION (ADR 0070): the task command services are application services that orchestrate the Tasks, Projects and
        // Identity ports in one use case (load task, check project access and archived state, reserve a task number), so
        // they are the one place allowed to span modules. The model and ports in Domain.Contracts stay checked.
        // DECISION (ADR 0074, task 3.2): the project access guard is the same kind of orchestrator: it joins the Projects and
        // Identity ports (access check) with the Tasks ports (task -> project), so it is the second allowed namespace.
        // Review 1 #7 (task 3.2): the two orchestrator namespaces are not skipped wholesale; each may reach only the modules its
        // use cases need, so a future type there that drifts into another module still fails.
        var crossModuleAllowance = new Dictionary<string, string[]>
        {
            [TaskCommandsNamespace] = ["Tasks", "Projects", "Identity", "Agents"],
            [ProjectAccessNamespace] = ["Projects", "Identity", "Tasks"],
            // DECISION (ADR 0160): the Done handler coordinates a task event with the project repository link and post-commit sync port.
            ["TaskPilot.Domain.Projects.Repositories"] = ["Tasks"],
            // DECISION (ADR 0089, task 3.4): the activity handlers are the third orchestrator namespace: an entry needs the project key
            // (task key "TP-42") and the display name of a person, so they read the Projects and Identity ports, and nothing else.
            // DECISION (ADR 0116, task 3.6 WS1): the agent-run activity handlers read the run (model, template, duration) and the
            // provider kind for the cost (ILlmPricing), so the namespace may also reach the Agents module.
            // DECISION (ADR 0119, task 3.6): RefinementEvaluated is written from the refinement round event, so the activity
            // namespace also reads the Agents model.
            [TaskActivityNamespace] = ["Tasks", "Projects", "Identity", "Agents"],
            // DECISION (ADR 0115, task 3.6): the agent runtime contract hands a handler the run's task (C8), so the abstractions
            // may name the Tasks model; the runtime and handler namespaces (WS1, WS2) add their own entries when they need them.
            [AgentRuntimeAbstractionsNamespace] = ["Tasks"],
            // DECISION (ADR 0116, task 3.6 WS1): the executor loads the run's task (ITaskItemRepository) to hand it to the handler.
            [AgentRuntimeNamespace] = ["Tasks"],
            // DECISION (ADR 0119, task 3.6): the analyst handler stages comments and the promotion on the task, reads the
            // project's repository link and adds the promotion-failure activity entry.
            [AnalystNamespace] = ["Tasks", "Projects"],
            // DECISION (ADR 0129, task 3.8 WS2): the pipeline handler reads the run's task (sections, start checks) and the project
            // (archived, repository link, task key); it writes neither.
            [PipelineNamespace] = ["Tasks", "Projects"],
            // DECISION (3.6 WS3): agent API application services join run/refinement, provider, project and task ports for one use case.
            [AgentRunsServicesNamespace] = ["Agents", "Providers", "Projects", "Tasks"],
            [AgentRefinementServicesNamespace] = ["Agents", "Providers", "Projects", "Tasks"],
            // DECISION (ADR 0164): a delivery carries the change of a task's run to the repository of its project, so the aggregate, its
            // rules and ports, and the services in this namespace use both models.
            ["TaskPilot.Domain.Agents.Deliveries"] = ["Tasks", "Projects"],
            // DECISION (ADR 0127, tasks 3.7/3.8 WS1): the hand-over service implements the Tasks port IAgentAssignment (C12): it
            // loads the task through the project access guard, applies Assign/Reassign and answers the task read model.
            ["TaskPilot.Domain.Agents.Handover"] = ["Tasks", "Projects"],
            // DECISION (ADR 0141): the retry service loads the task through the project access guard, clears the agent's block, adds
            // the instruction note and queues the run, like the hand-over.
            ["TaskPilot.Domain.Agents.Retry"] = ["Tasks", "Projects"],
            // DECISION (ADR 0128, 0132): task memory is built from the task; the summary services (WS3) also read projects, runs and users.
            ["TaskPilot.Domain.Agents.Memory"] = ["Agents", "Projects", "Tasks", "Identity"],
            // DECISION (ADR 0128, C16): the choreography handlers move, block, reassign and summarise the run's task.
            ["TaskPilot.Domain.Agents.Choreography"] = ["Tasks"],
        };

        foreach (var type in DomainAssembly.AllTypes)
        {
            var module = DomainAssembly.ModuleOf(type);
            var allowed = type.Namespace is { } typeNamespace && crossModuleAllowance.TryGetValue(typeNamespace, out var extra)
                ? extra
                : [];
            foreach (var used in SignatureTypes(type))
            {
                var usedModule = used.Namespace is { } ns && ns.StartsWith(DomainAssembly.RootNamespace + ".", StringComparison.Ordinal)
                    ? DomainAssembly.ModuleOf(used)
                    : string.Empty;

                if (usedModule.Length > 0 && usedModule != module && usedModule != "Common" && !allowed.Contains(usedModule))
                {
                    violations.Add($"{type.FullName} -> {used.FullName}");
                }
            }
        }

        Assert.Empty(violations.Distinct());
    }

    [Fact]
    public void CommonDoesNotDependOnAnyOtherModule()
    {
        var violations = DomainAssembly.AllTypes
            .Where(t => DomainAssembly.ModuleOf(t) == "Common")
            .SelectMany(t => SignatureTypes(t).Select(used => (Type: t, Used: used)))
            .Where(pair => pair.Used.Namespace is { } ns
                && ns.StartsWith(DomainAssembly.RootNamespace + ".", StringComparison.Ordinal)
                && DomainAssembly.ModuleOf(pair.Used) != "Common")
            .Select(pair => $"{pair.Type.FullName} -> {pair.Used.FullName}");

        Assert.Empty(violations.Distinct());
    }

    [Fact]
    public void DomainNeverReadsTheSystemClock()
    {
        // DECISION (ADR 0119, task 3.6): a run handler reads its time from the run clock it is handed (AgentRunContext.Clock, an
        // injected TimeProvider faked in tests, C8), so TimeProvider.GetUtcNow is allowed in the analyst namespace only.
        // DECISION (ADR 0129, task 3.8 WS2): the pipeline handler reads the same run clock for the proposal's creation time.
        var reads = DomainAssembly.AllTypes
            .Where(type => !(type.Namespace == AnalystNamespace && type.FullName!.StartsWith(AnalystNamespace + ".AnalystRunHandler", StringComparison.Ordinal)))
            .Where(type => !(type.Namespace == PipelineNamespace && type.FullName!.StartsWith(PipelineNamespace + ".PipelineRunHandler", StringComparison.Ordinal)))
            .SelectMany(ClockReads.AllMethods)
            .SelectMany(method => ClockReads.In(method).Select(call => $"{method.DeclaringType!.FullName}.{method.Name} calls {call}"));

        Assert.Empty(reads);
    }

    [Fact]
    public void ClockReadScannerDetectsUtcNowCalls()
    {
        var method = typeof(DependencyConventionTests).GetMethod(nameof(ReadsTheClock), AllMembers)!;

        Assert.Equal(["System.DateTimeOffset.get_UtcNow"], ClockReads.In(method));
    }

    private static DateTimeOffset ReadsTheClock() => DateTimeOffset.UtcNow;

    private static IEnumerable<Type> SignatureTypes(Type type)
    {
        var used = new List<Type>();
        if (type.BaseType is not null)
        {
            used.Add(type.BaseType);
        }

        used.AddRange(type.GetInterfaces());

        foreach (var field in type.GetFields(AllMembers))
        {
            used.Add(field.FieldType);
        }

        foreach (var constructor in type.GetConstructors(AllMembers))
        {
            used.AddRange(constructor.GetParameters().Select(p => p.ParameterType));
        }

        foreach (var method in type.GetMethods(AllMembers))
        {
            used.Add(method.ReturnType);
            used.AddRange(method.GetParameters().Select(p => p.ParameterType));
        }

        return used.SelectMany(Flatten);
    }

    private static IEnumerable<Type> Flatten(Type type)
    {
        if (type.HasElementType)
        {
            return Flatten(type.GetElementType()!);
        }

        return type.IsGenericType
            ? type.GetGenericArguments().SelectMany(Flatten).Append(type.GetGenericTypeDefinition())
            : [type];
    }
}
