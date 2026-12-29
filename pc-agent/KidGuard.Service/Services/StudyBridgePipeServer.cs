using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;

namespace KidGuard.Service.Services;

public sealed class StudyBridgeRequest
{
    [JsonPropertyName("op")]
    public string Op { get; set; } = string.Empty;

    [JsonPropertyName("protocolVersion")]
    public int ProtocolVersion { get; set; } = 1;

    [JsonPropertyName("active")]
    public bool Active { get; set; }

    [JsonPropertyName("examLevel")]
    public string ExamLevel { get; set; } = "normal";

    [JsonPropertyName("expiresAtUtc")]
    public string ExpiresAtUtc { get; set; } = string.Empty;

    [JsonPropertyName("eventKey")]
    public string EventKey { get; set; } = string.Empty;

    [JsonPropertyName("eventId")]
    public string EventId { get; set; } = string.Empty;

    [JsonPropertyName("attemptId")]
    public string AttemptId { get; set; } = string.Empty;

    [JsonPropertyName("issueId")]
    public string IssueId { get; set; } = string.Empty;

    [JsonPropertyName("snapshotId")]
    public string SnapshotId { get; set; } = string.Empty;

    [JsonPropertyName("examCode")]
    public string ExamCode { get; set; } = string.Empty;

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "exam";

    [JsonPropertyName("activityType")]
    public string ActivityType { get; set; } = string.Empty;

    [JsonPropertyName("subject")]
    public int Subject { get; set; }

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("runId")]
    public string RunId { get; set; } = string.Empty;

    [JsonPropertyName("score")]
    public double? Score { get; set; }

    [JsonPropertyName("rawScoreExact")]
    public string RawScoreExact { get; set; } = string.Empty;

    [JsonPropertyName("maxScoreExact")]
    public string MaxScoreExact { get; set; } = string.Empty;

    [JsonPropertyName("isExactPerfect")]
    public bool? IsExactPerfect { get; set; }

    [JsonPropertyName("pending")]
    public int Pending { get; set; }

    [JsonPropertyName("totalQuestions")]
    public int TotalQuestions { get; set; }

    [JsonPropertyName("answeredQuestions")]
    public int AnsweredQuestions { get; set; }

    [JsonPropertyName("correctQuestions")]
    public int CorrectQuestions { get; set; }

    [JsonPropertyName("incorrectQuestions")]
    public int IncorrectQuestions { get; set; }

    [JsonPropertyName("blankQuestions")]
    public int BlankQuestions { get; set; }

    [JsonPropertyName("usedHint")]
    public bool UsedHint { get; set; }

    [JsonPropertyName("usedAi")]
    public bool UsedAi { get; set; }

    [JsonPropertyName("isRetake")]
    public bool IsRetake { get; set; }

    [JsonPropertyName("matrixValid")]
    public bool? MatrixValid { get; set; }

    [JsonPropertyName("protectionStatus")]
    public string ProtectionStatus { get; set; } = string.Empty;

    [JsonPropertyName("completedAt")]
    public string CompletedAt { get; set; } = string.Empty;

    [JsonPropertyName("gradedAt")]
    public string GradedAt { get; set; } = string.Empty;
}

public sealed class StudyBridgeResponse
{
    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }

    [JsonPropertyName("protocolVersion")]
    public int ProtocolVersion { get; set; } = KidGuardConstants.StudyBridgeProtocolVersion;

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("aiBlockActive")]
    public bool AiBlockActive { get; set; }

    [JsonPropertyName("grantedMinutes")]
    public int GrantedMinutes { get; set; }

    [JsonPropertyName("outcome")]
    public string? Outcome { get; set; }

    [JsonPropertyName("mathToday")]
    public int MathToday { get; set; }

    [JsonPropertyName("vietnameseToday")]
    public int VietnameseToday { get; set; }

    [JsonPropertyName("totalMinutesToday")]
    public int TotalMinutesToday { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }
}

/// <summary>
/// Local Named Pipe bridge (<see cref="KidGuardConstants.StudyBridgePipeName"/>) running inside
/// <c>KidGuard.Service</c> (SYSTEM) to receive exam-active signals and study completion events from KidStudy.
/// </summary>
public sealed class StudyBridgePipeServer
{
    private const int MaxPayloadLength = 8192;
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly ILogger _logger;
    private readonly Action<bool, string?> _onExamStateChanged;
    private readonly Func<StudyCompletionPayload, CancellationToken, Task<StudyRewardDecision>> _onStudyCompleted;
    private readonly Func<bool> _isAiBlockActive;

    public StudyBridgePipeServer(
        ILogger logger,
        Action<bool, string?> onExamStateChanged,
        Func<StudyCompletionPayload, CancellationToken, Task<StudyRewardDecision>> onStudyCompleted,
        Func<bool> isAiBlockActive)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _onExamStateChanged = onExamStateChanged ?? throw new ArgumentNullException(nameof(onExamStateChanged));
        _onStudyCompleted = onStudyCompleted ?? throw new ArgumentNullException(nameof(onStudyCompleted));
        _isAiBlockActive = isAiBlockActive ?? throw new ArgumentNullException(nameof(isAiBlockActive));
    }

    public async Task RunAsync(CancellationToken stoppingToken)
    {
        PipeSecurity pipeSecurity = BuildPipeSecurity();

        while (!stoppingToken.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = NamedPipeServerStreamAcl.Create(
                    KidGuardConstants.StudyBridgePipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    inBufferSize: MaxPayloadLength,
                    outBufferSize: MaxPayloadLength,
                    pipeSecurity);

                await pipe.WaitForConnectionAsync(stoppingToken).ConfigureAwait(false);
                NamedPipeServerStream connected = pipe;
                pipe = null;

                _ = Task.Run(() => HandleClientAsync(connected, stoppingToken), CancellationToken.None);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                pipe?.Dispose();
                return;
            }
            catch (Exception ex)
            {
                pipe?.Dispose();
                _logger.LogDebug(ex, "Error accepting StudyBridgePipeServer connection; retrying.");
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken stoppingToken)
    {
        await using (pipe)
        {
            try
            {
                using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                readCts.CancelAfter(TimeSpan.FromSeconds(5));

                string? rawLine = await reader.ReadLineAsync(readCts.Token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(rawLine) || rawLine.Length > MaxPayloadLength)
                {
                    await WriteResponseAsync(pipe, new StudyBridgeResponse
                    {
                        Ok = false,
                        Error = "Invalid payload."
                    }, stoppingToken).ConfigureAwait(false);
                    return;
                }

                StudyBridgeRequest? req = JsonSerializer.Deserialize<StudyBridgeRequest>(rawLine, JsonOptions);
                if (req is null || string.IsNullOrWhiteSpace(req.Op))
                {
                    await WriteResponseAsync(pipe, new StudyBridgeResponse
                    {
                        Ok = false,
                        Error = "Missing op."
                    }, stoppingToken).ConfigureAwait(false);
                    return;
                }

                StudyBridgeResponse response = await DispatchAsync(req, stoppingToken).ConfigureAwait(false);
                await WriteResponseAsync(pipe, response, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Normal shutdown
            }
            catch (IOException)
            {
                // Client disconnected early
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Error handling StudyBridgePipeServer client.");
            }
        }
    }

    internal async Task<StudyBridgeResponse> DispatchAsync(
        StudyBridgeRequest req,
        CancellationToken cancellationToken)
    {
        string op = req.Op.Trim().ToLowerInvariant();
        if (op == "ping")
        {
            return new StudyBridgeResponse
            {
                Ok = true,
                Version = KidGuardConstants.AppVersion,
                ProtocolVersion = KidGuardConstants.StudyBridgeProtocolVersion,
                Status = "internal_ready",
                AiBlockActive = _isAiBlockActive()
            };
        }

        if (op == "exam_state")
        {
            string lvl = string.Equals(req.ExamLevel, "strict", StringComparison.OrdinalIgnoreCase) ? "strict" : "normal";
            string safeLabel = string.IsNullOrWhiteSpace(req.Label) ? string.Empty : req.Label.Trim();
            if (safeLabel.Length > 120) safeLabel = safeLabel[..120];
            _onExamStateChanged(req.Active, string.IsNullOrWhiteSpace(safeLabel) ? null : $"{safeLabel} [{lvl}]");
            return new StudyBridgeResponse
            {
                Ok = true,
                ProtocolVersion = KidGuardConstants.StudyBridgeProtocolVersion,
                Status = "internal_ready",
                AiBlockActive = _isAiBlockActive()
            };
        }

        if (op == "study_completed")
        {
            var payload = new StudyCompletionPayload
            {
                ProtocolVersion = req.ProtocolVersion > 0 ? req.ProtocolVersion : 1,
                EventKey = req.EventKey ?? string.Empty,
                EventId = string.IsNullOrWhiteSpace(req.EventId) ? (req.EventKey ?? string.Empty) : req.EventId,
                AttemptId = req.AttemptId ?? string.Empty,
                IssueId = req.IssueId ?? string.Empty,
                SnapshotId = req.SnapshotId ?? string.Empty,
                ExamCode = req.ExamCode ?? string.Empty,
                Kind = string.IsNullOrWhiteSpace(req.Kind) ? "exam" : req.Kind.Trim(),
                ActivityType = req.ActivityType ?? string.Empty,
                Subject = req.Subject,
                Label = req.Label ?? string.Empty,
                RunId = req.RunId ?? string.Empty,
                Score = req.Score,
                RawScoreExact = req.RawScoreExact ?? string.Empty,
                MaxScoreExact = req.MaxScoreExact ?? string.Empty,
                IsExactPerfect = req.IsExactPerfect,
                Pending = Math.Max(0, req.Pending),
                TotalQuestions = Math.Max(0, req.TotalQuestions),
                AnsweredQuestions = Math.Max(0, req.AnsweredQuestions),
                CorrectQuestions = Math.Max(0, req.CorrectQuestions),
                IncorrectQuestions = Math.Max(0, req.IncorrectQuestions),
                BlankQuestions = Math.Max(0, req.BlankQuestions),
                UsedHint = req.UsedHint,
                UsedAi = req.UsedAi,
                IsRetake = req.IsRetake,
                MatrixValid = req.MatrixValid,
                ProtectionStatus = req.ProtectionStatus ?? string.Empty,
                CompletedAt = req.CompletedAt ?? string.Empty,
                GradedAt = req.GradedAt ?? string.Empty
            };

            StudyRewardDecision decision = await _onStudyCompleted(payload, cancellationToken).ConfigureAwait(false);
            return new StudyBridgeResponse
            {
                Ok = true,
                ProtocolVersion = KidGuardConstants.StudyBridgeProtocolVersion,
                Status = "internal_ready",
                AiBlockActive = _isAiBlockActive(),
                GrantedMinutes = decision.GrantedMinutes,
                Outcome = decision.Outcome.ToString(),
                MathToday = decision.MathGrantedToday,
                VietnameseToday = decision.VietnameseGrantedToday,
                TotalMinutesToday = decision.TotalMinutesGrantedToday
            };
        }

        return new StudyBridgeResponse
        {
            Ok = false,
            Error = $"Unknown op: {req.Op}"
        };
    }

    private static async Task WriteResponseAsync(
        NamedPipeServerStream pipe,
        StudyBridgeResponse response,
        CancellationToken ct)
    {
        string json = JsonSerializer.Serialize(response, JsonOptions);
        using var writer = new StreamWriter(pipe, Utf8NoBom, bufferSize: 4096, leaveOpen: true);
        await writer.WriteLineAsync(json.AsMemory(), ct).ConfigureAwait(false);
        await writer.FlushAsync(ct).ConfigureAwait(false);
    }

    private static PipeSecurity BuildPipeSecurity()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));
        return security;
    }
}
