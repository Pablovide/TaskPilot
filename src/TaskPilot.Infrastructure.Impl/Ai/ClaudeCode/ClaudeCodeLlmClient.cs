using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Processes;

namespace TaskPilot.Infrastructure.Ai.ClaudeCode;

/// <summary>
/// <see cref="ILlmClient"/> over the Claude Code CLI (C3-C5, ADR 0148, 0149): one call is one process and one provider attempt.
/// Warnings carry the error code and model only; the process output is logged only at Debug in Development, without the credential.
/// </summary>
public sealed partial class ClaudeCodeLlmClient : ILlmClient
{
    public const int MaxStdinBytes = 9 * 1024 * 1024;

    // DECISION: Linux limits one argument to 128 KiB. A longer system prompt would fail to start and read as "not installed", so it
    // is refused as too large (rejected: moving it to stdin, which would mix instructions with untrusted content).
    public const int MaxSystemPromptBytes = 128 * 1024 - 1;

    private readonly string _model;
    private readonly string _credential;
    private readonly CredentialKind _credentialKind;
    private readonly decimal? _maxUsdPerCall;
    private readonly ClaudeCodeOptions _options;
    private readonly IProcessRunner _runner;
    private readonly SemaphoreSlim _slots;
    private readonly bool _isDevelopment;
    private readonly ILogger<ClaudeCodeLlmClient> _logger;

    public ClaudeCodeLlmClient(
        string model,
        string credential,
        CredentialKind credentialKind,
        decimal? maxUsdPerCall,
        ClaudeCodeOptions options,
        IProcessRunner runner,
        SemaphoreSlim slots,
        bool isDevelopment,
        ILogger<ClaudeCodeLlmClient> logger)
    {
        ArgumentException.ThrowIfNullOrEmpty(credential);
        _model = model;
        _credential = credential;
        _credentialKind = credentialKind;
        _maxUsdPerCall = maxUsdPerCall;
        _options = options;
        _runner = runner;
        _slots = slots;
        _isDevelopment = isDevelopment;
        _logger = logger;
    }

    public async Task<LlmResult<T>> CompleteAsync<T>(LlmRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.OutputSchema is null || request.OutputSchema.OutputType != typeof(T)
            || request.MaxOutputTokens <= 0 || request.Messages is null)
        {
            return Failed(LlmResult.Fail<T>(LlmErrors.InvalidRequest));
        }

        string schema;
        try
        {
            using var document = JsonDocument.Parse(request.OutputSchema.JsonSchema);
            schema = JsonSerializer.Serialize(document.RootElement);
        }
        catch (JsonException)
        {
            return Failed(LlmResult.Fail<T>(LlmErrors.InvalidRequest));
        }

        var systemPrompt = request.SystemPrompt ?? string.Empty;
        var input = ClaudeCodeStdinFormatter.Format(request.Messages);
        if (Encoding.UTF8.GetByteCount(input) > MaxStdinBytes || Encoding.UTF8.GetByteCount(systemPrompt) > MaxSystemPromptBytes)
        {
            return Failed(LlmResult.Fail<T>(LlmErrors.ContextTooLarge));
        }

        var arguments = ClaudeCodeArgumentsBuilder.Build(_model, systemPrompt, schema, _options.Turns, _maxUsdPerCall, _credentialKind);

        // The wait for a slot is not part of the request timeout; the caller's token still ends it.
        await _slots.WaitAsync(cancellationToken);
        try
        {
            using var directory = ClaudeCodeWorkDirectory.Create(_options.Root);
            var run = await _runner.RunAsync(
                new ProcessRunRequest
                {
                    FileName = _options.Executable,
                    Arguments = arguments,
                    Environment = ClaudeCodeEnvironmentBuilder.Build(
                        directory.Home, directory.Config, _credential, _credentialKind, Environment.GetEnvironmentVariable),
                    WorkingDirectory = directory.Work,
                    StandardInput = input,
                    Timeout = request.Timeout ?? _options.RequestTimeout,
                    MaxOutputBytes = _options.OutputBytes,
                },
                cancellationToken);

            var result = Map<T>(run, request, systemPrompt.Length + input.Length);

            return result.IsSuccess ? result : Failed(result);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // DECISION: a work root that cannot be used means the CLI cannot run on this server.
            LogRunFault(_model, exception.GetType().Name);
            return Failed(LlmResult.Fail<T>(LlmErrors.ProviderNotInstalled));
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
        {
            // Only the type: the message of a process fault could quote the environment.
            LogRunFault(_model, exception.GetType().Name);
            return Failed(LlmResult.Fail<T>(LlmErrors.ProviderUnavailable));
        }
        finally
        {
            _slots.Release();
        }
    }

    private LlmResult<T> Map<T>(ProcessRunResult run, LlmRequest request, long inputCharacters)
    {
        if (run.StartFailed)
        {
            return LlmResult.Fail<T>(LlmErrors.ProviderNotInstalled);
        }

        // Scrubbed once, here, so neither a log line nor a failure's raw text can carry the credential.
        var output = Scrub(run.StandardOutput);
        var error = Scrub(run.StandardError);
        if (_isDevelopment && _logger.IsEnabled(LogLevel.Debug))
        {
            LogOutput(run.ExitCode, (long)run.Duration.TotalMilliseconds, output, error);
        }

        if (run.OutputLimitExceeded)
        {
            return LlmResult.Fail<T>(LlmFailure.InvalidOutput(string.Empty, "$: the output exceeded the size limit.", null, _model));
        }

        return run.TimedOut
            ? LlmResult.Fail<T>(LlmFailure.TimedOut())
            : ClaudeCodeResultParser.Parse<T>(run.ExitCode, output, error, request.OutputSchema, _model, inputCharacters);
    }

    private string Scrub(string text) => text.Replace(_credential, "*****", StringComparison.Ordinal);

    private LlmResult<T> Failed<T>(LlmResult<T> result)
    {
        LogFailure(result.Failure.IsTimeout ? "Llm.ProviderTimeout" : result.Error.Code, _model);
        return result;
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "LLM call failed: error {ErrorCode}, provider ClaudeCodeCli, model {Model}")]
    private partial void LogFailure(string errorCode, string model);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Claude Code CLI could not be run: model {Model}, exception {ExceptionType}")]
    private partial void LogRunFault(string model, string exceptionType);

    [LoggerMessage(EventId = 3, Level = LogLevel.Debug, Message = "Claude Code CLI exit {ExitCode} after {DurationMs} ms; stdout: {Output}; stderr: {Error}")]
    private partial void LogOutput(int exitCode, long durationMs, string output, string error);
}
