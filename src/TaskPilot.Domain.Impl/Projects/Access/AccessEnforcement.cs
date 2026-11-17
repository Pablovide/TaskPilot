namespace TaskPilot.Domain.Projects.Access;

/// <summary>How the service behind a <c>ProjectAccess</c> operation enforces the project rule.</summary>
public enum AccessEnforcement
{
    /// <summary>The service loads the project or task through <see cref="ProjectAccessGuard"/> (per-resource check).</summary>
    Guard,

    /// <summary>The read store filters with <c>ProjectVisibility.VisibleTo</c>, the SQL twin of the guard rule (B4).</summary>
    VisibilityFilter,
}
