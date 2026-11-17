namespace TaskPilot.Domain.Identity.Queries;

/// <summary>One page of users; <see cref="NextCursor"/> is null on the last page. Own type: modules may not share ReadPage across Identity and Tasks.</summary>
public sealed record UserReadPage(IReadOnlyList<UserReadModel> Items, string? NextCursor);
