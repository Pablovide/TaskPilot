namespace TaskPilot.Domain.Common.Results;

public sealed record DomainError(string Code, string Description, ErrorType Type = ErrorType.Failure)
{
    public static readonly DomainError None = new(string.Empty, string.Empty);

    public static readonly DomainError NullValue = new("Common.NullValue", "A null value was provided.");

    public static DomainError Failure(string code, string description) =>
        new(code, description, ErrorType.Failure);

    public static DomainError Validation(string code, string description) =>
        new(code, description, ErrorType.Validation);

    public static DomainError NotFound(string code, string description) =>
        new(code, description, ErrorType.NotFound);

    public static DomainError Conflict(string code, string description) =>
        new(code, description, ErrorType.Conflict);

    public static DomainError Forbidden(string code, string description) =>
        new(code, description, ErrorType.Forbidden);
}
