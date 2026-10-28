namespace TaskPilot.Api.Http;

internal static partial class ApiLog
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Unexpected domain failure {DomainCode} (trace {TraceId})")]
    public static partial void UnexpectedDomainFailure(ILogger logger, string domainCode, string traceId);

    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Unhandled exception (trace {TraceId})")]
    public static partial void UnhandledException(ILogger logger, Exception exception, string traceId);
}
