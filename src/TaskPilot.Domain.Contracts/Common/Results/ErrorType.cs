namespace TaskPilot.Domain.Common.Results;

public enum ErrorType
{
    Failure = 0,
    Validation = 1,
    NotFound = 2,
    Conflict = 3,
    Forbidden = 4,
    PreconditionFailed = 5,
    PreconditionRequired = 6,
}
