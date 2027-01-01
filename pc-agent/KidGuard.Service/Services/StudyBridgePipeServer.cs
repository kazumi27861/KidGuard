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
    [JsonPropertyName("protocolVersion")]
    public int? ProtocolVersion { get; set; }

    [JsonPropertyName("op")]
    public string Op { get; set; } = string.Empty;

    [JsonPropertyName("active")]
    public bool Active { get; set; }

    [JsonPropertyName("sessionId")]
    public string? SessionId { get; set; }

    [JsonPropertyName("eventId")]
    public string? EventId { get; set; }

    [JsonPropertyName("eventKey")]
    public string EventKey { get; set; } = string.Empty;

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "exam";

    [JsonPropertyName("activityMode")]
    public string? ActivityMode { get; set; }

    [JsonPropertyName("sessionState")]
    public string? SessionState { get; set; }

    [JsonPropertyName("sequenceNumber")]
    public long SequenceNumber { get; set; }

    [JsonPropertyName("heartbeat")]
    public bool Heartbeat { get; set; }

    [JsonPropertyName("startedAt")]
    public string? StartedAt { get; set; }

    [JsonPropertyName("capabilities")]
    public List<string>? Capabilities { get; set; }

    [JsonPropertyName("subject")]
    public int Subject { get; set; }

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("runId")]
    public string RunId { get; set; } = string.Empty;

    [JsonPropertyName("score")]
    public double? Score { get; set; }

    [JsonPropertyName("pending")]
    public int Pending { get; set; }

    [JsonPropertyName("totalQuestions")]
    public int TotalQuestions { get; set; }

    [JsonPropertyName("usedHint")]
    public bool UsedHint { get; set; }
}

public sealed class StudyBridgeResponse
{
    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }

    [JsonPropertyName("protocolVersion")]
    public int ProtocolVersion { get; set; } = 2;

    [JsonPropertyName("supportedProtocolVersions")]
    public int[]? SupportedProtocolVersions { get; set; }

    [JsonPropertyName("effectiveState")]
    public string? EffectiveState { get; set; }

    [JsonPropertyName("aiBlockActive")]
    public bool AiBlockActive { get; set; }

    [JsonPropertyName("internalAiDecision")]
    public string? InternalAiDecision { get; set; }

    [JsonPropertyName("requiresKidStudyProtocolV2")]
    public bool? RequiresKidStudyProtocolV2 { get; set; }

    [JsonPropertyName("connectionUnstable")]
    public bool? ConnectionUnstable { get; set; }

    [JsonPropertyName("activeSessionCount")]
    public int? ActiveSessionCount { get; set; }

    [JsonPropertyName("reasonCode")]
    public string? ReasonCode { get; set; }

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
/// Hardened Named Pipe bridge (<see cref="KidGuardConstants.StudyBridgePipeName"/>) running inside
/// <c>KidGuard.Service</c> (SYSTEM, <c>#if KIDGUARD_INTERNAL_ONLY</c>) for KidStudy v1 and v2 IPC (KG-AI-04, KG-AI-08).
/// Enforces caller process identity verification, per-PID rate limiting, payload bounds, timeouts, and fail-safe policy retention.
/// </summary>
public sealed class StudyBridgePipeServer
{
    public const int MaxPayloadLength = 8192;
    public const int RateLimitMaxRequests = 60;
    public static readonly TimeSpan RateLimitWindow = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(3);
    private const int MaxTrackedRateLimitPids = 128;

    private static readonly int[] SupportedProtocols = [1, 2];
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly ILogger _logger;
    private readonly Func<KidStudySessionEvent, KidStudySessionUpdateResult> _onSessionEvent;
    private readonly Func<StudyCompletionPayload, string?, int, int, CancellationToken, Task<StudyRewardDecision>> _onStudyCompleted;
    private readonly Func<KidStudyEffectivePolicy> _getEffectivePolicy;
    private readonly Func<bool> _isParentVerifiedOnService;
    private readonly IKidStudyProcessProbe? _processProbe;
    private readonly Func<DateTime> _utcNowProvider;

    private readonly object _rateLimitLock = new();
    private readonly Dictionary<int, Queue<DateTime>> _rateLimitByPid = new();

    public StudyBridgePipeServer(
        ILogger logger,
        Func<KidStudySessionEvent, KidStudySessionUpdateResult> onSessionEvent,
        Func<StudyCompletionPayload, string?, int, int, CancellationToken, Task<StudyRewardDecision>> onStudyCompleted,
        Func<KidStudyEffectivePolicy> getEffectivePolicy,
        Func<bool>? isParentVerifiedOnService = null,
        IKidStudyProcessProbe? processProbe = null,
        Func<DateTime>? utcNowProvider = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _onSessionEvent = onSessionEvent ?? throw new ArgumentNullException(nameof(onSessionEvent));
        _onStudyCompleted = onStudyCompleted ?? throw new ArgumentNullException(nameof(onStudyCompleted));
        _getEffectivePolicy = getEffectivePolicy ?? throw new ArgumentNullException(nameof(getEffectivePolicy));
        _isParentVerifiedOnService = isParentVerifiedOnService ?? (() => false);
        _processProbe = processProbe;
        _utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);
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
                _logger.LogWarning(ex, "StudyBridgePipeServer accept failed; retrying.");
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
                int clientPid = 0;
                int clientSessionId = -1;

                if (_processProbe is not null
                    && !_processProbe.TryAuthenticatePipeClient(pipe, out clientPid, out clientSessionId, out string authReason))
                {
                    _logger.LogWarning(
                        "StudyBridgePipeServer rejected unauthenticated client (Pid={Pid}, Session={Session}, Reason={Reason}).",
                        clientPid,
                        clientSessionId,
                        authReason);
                    await WriteResponseAsync(pipe, BuildErrorResponse("Unauthorized client.", authReason), stoppingToken)
                        .ConfigureAwait(false);
                    return;
                }

                if (!CheckRateLimit(clientPid))
                {
                    _logger.LogWarning("StudyBridgePipeServer rate-limited client (Pid={Pid}).", clientPid);
                    await WriteResponseAsync(pipe, BuildErrorResponse("Rate limit exceeded.", "RATE_LIMITED"), stoppingToken)
                        .ConfigureAwait(false);
                    return;
                }

                using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                readCts.CancelAfter(ReadTimeout);

                string? rawLine = await reader.ReadLineAsync(readCts.Token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(rawLine) || rawLine.Length > MaxPayloadLength)
                {
                    await WriteResponseAsync(pipe, BuildErrorResponse("Invalid payload.", "INVALID_PAYLOAD"), stoppingToken)
                        .ConfigureAwait(false);
                    return;
                }

                StudyBridgeRequest? req;
                try
                {
                    req = JsonSerializer.Deserialize<StudyBridgeRequest>(rawLine, JsonOptions);
                }
                catch (JsonException)
                {
                    // Malformed JSON must NEVER weaken active protection (KG-AI-08)
                    await WriteResponseAsync(pipe, BuildErrorResponse("Malformed JSON.", "MALFORMED_JSON"), stoppingToken)
                        .ConfigureAwait(false);
                    return;
                }

                if (req is null || string.IsNullOrWhiteSpace(req.Op))
                {
                    await WriteResponseAsync(pipe, BuildErrorResponse("Missing op.", "MISSING_OP"), stoppingToken)
                        .ConfigureAwait(false);
                    return;
                }

                StudyBridgeResponse response = await DispatchAsync(req, clientPid, clientSessionId, stoppingToken)
                    .ConfigureAwait(false);
                await WriteResponseAsync(pipe, response, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Normal shutdown
            }
            catch (OperationCanceledException)
            {
                _logger.LogDebug("StudyBridgePipeServer client request timed out.");
            }
            catch (IOException)
            {
                // Client disconnected early
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unexpected error handling StudyBridgePipeServer client.");
            }
        }
    }

    internal async Task<StudyBridgeResponse> DispatchAsync(
        StudyBridgeRequest req,
        int callerPid = 0,
        int callerWindowsSessionId = -1,
        CancellationToken cancellationToken = default)
    {
        if (callerPid > 0 && !CheckRateLimit(callerPid))
        {
            return BuildErrorResponse("Rate limit exceeded.", "RATE_LIMITED");
        }

        string op = (req.Op ?? string.Empty).Trim().ToLowerInvariant();
        int protocolVersion = req.ProtocolVersion is >= 1 and <= 10 ? req.ProtocolVersion.Value : 1;
        bool parentVerified = _isParentVerifiedOnService();

        if (op is "ping" or "status")
        {
            KidStudyEffectivePolicy policy = _getEffectivePolicy();
            return BuildPolicyResponse(ok: true, policy, reasonCode: "OK", includeCapabilities: true);
        }

        // Legacy v1 backward-compatible exam_state op
        if (op == "exam_state")
        {
            KidStudySessionState requested = req.Active
                ? KidStudySessionState.ExamActive
                : KidStudySessionState.Inactive;
            string sid = !string.IsNullOrWhiteSpace(req.SessionId)
                ? req.SessionId.Trim()
                : (!string.IsNullOrWhiteSpace(req.RunId)
                    ? $"run:{req.RunId.Trim()}"
                    : KidStudySessionManager.LegacyV1ExamSessionId);

            var ev = new KidStudySessionEvent(
                ProtocolVersion: protocolVersion,
                SessionId: sid,
                RunId: string.IsNullOrWhiteSpace(req.RunId) ? null : req.RunId.Trim(),
                RequestedState: requested,
                SequenceNumber: req.SequenceNumber,
                EventId: req.EventId,
                IsHeartbeat: req.Heartbeat,
                IsExplicitEnd: !req.Active,
                IsCompletionEvent: false,
                CallerProcessId: callerPid,
                CallerWindowsSessionId: callerWindowsSessionId,
                IsParentVerifiedOnService: parentVerified,
                ActivityMode: req.ActivityMode);

            KidStudySessionUpdateResult update = _onSessionEvent(ev);
            return BuildPolicyResponse(ok: update.Accepted, update.Policy, update.ReasonCode);
        }

        // Extended v2 session lifecycle ops
        if (op is "session_update" or "session_heartbeat" or "session_end")
        {
            int effectiveProto = Math.Max(2, protocolVersion);
            if (string.IsNullOrWhiteSpace(req.SessionId) && string.IsNullOrWhiteSpace(req.RunId))
            {
                return BuildErrorResponse("Missing sessionId.", "MISSING_SESSION_ID");
            }

            bool isEnd = op == "session_end";
            bool isHb = op == "session_heartbeat" || req.Heartbeat;
            KidStudySessionState requestedState = isEnd
                ? KidStudySessionState.Inactive
                : KidStudySessionManager.ParseState(req.SessionState, req.ActivityMode);

            var ev = new KidStudySessionEvent(
                ProtocolVersion: effectiveProto,
                SessionId: req.SessionId?.Trim() ?? string.Empty,
                RunId: string.IsNullOrWhiteSpace(req.RunId) ? null : req.RunId.Trim(),
                RequestedState: requestedState,
                SequenceNumber: req.SequenceNumber,
                EventId: req.EventId,
                IsHeartbeat: isHb,
                IsExplicitEnd: isEnd,
                IsCompletionEvent: false,
                CallerProcessId: callerPid,
                CallerWindowsSessionId: callerWindowsSessionId,
                IsParentVerifiedOnService: parentVerified,
                ActivityMode: req.ActivityMode);

            KidStudySessionUpdateResult update = _onSessionEvent(ev);
            return BuildPolicyResponse(ok: update.Accepted, update.Policy, update.ReasonCode);
        }

        // Study completion (v1 & v2) — NEVER turns off another unrelated concurrent exam session!
        if (op == "study_completed")
        {
            if (req.Score.HasValue && (double.IsNaN(req.Score.Value) || double.IsInfinity(req.Score.Value) || req.Score.Value < 0 || req.Score.Value > 10.5))
            {
                return BuildErrorResponse("Invalid score.", "INVALID_SCORE");
            }

            var payload = new StudyCompletionPayload
            {
                EventKey = req.EventKey ?? string.Empty,
                Kind = string.IsNullOrWhiteSpace(req.Kind) ? "exam" : req.Kind.Trim(),
                Subject = req.Subject,
                Label = req.Label ?? string.Empty,
                Score = req.Score,
                Pending = Math.Max(0, req.Pending),
                TotalQuestions = Math.Max(0, req.TotalQuestions),
                UsedHint = req.UsedHint
            };

            string? targetSessionOrRun = !string.IsNullOrWhiteSpace(req.SessionId)
                ? req.SessionId.Trim()
                : (!string.IsNullOrWhiteSpace(req.RunId)
                    ? req.RunId.Trim()
                    : ExtractRunIdFromEventKey(req.EventKey));

            StudyRewardDecision decision = await _onStudyCompleted(
                payload,
                targetSessionOrRun,
                protocolVersion,
                callerPid,
                cancellationToken).ConfigureAwait(false);

            KidStudyEffectivePolicy policy = _getEffectivePolicy();
            StudyBridgeResponse resp = BuildPolicyResponse(ok: true, policy, reasonCode: "COMPLETED");
            resp.GrantedMinutes = decision.GrantedMinutes;
            resp.Outcome = decision.Outcome.ToString();
            resp.MathToday = decision.MathGrantedToday;
            resp.VietnameseToday = decision.VietnameseGrantedToday;
            resp.TotalMinutesToday = decision.TotalMinutesGrantedToday;
            return resp;
        }

        return BuildErrorResponse($"Unknown op: {req.Op}", "UNKNOWN_OP");
    }

    internal bool CheckRateLimit(int pid)
    {
        if (pid <= 0)
        {
            return true;
        }

        DateTime now = _utcNowProvider();
        DateTime cutoff = now - RateLimitWindow;

        lock (_rateLimitLock)
        {
            if (!_rateLimitByPid.TryGetValue(pid, out Queue<DateTime>? queue))
            {
                if (_rateLimitByPid.Count >= MaxTrackedRateLimitPids)
                {
                    PruneStaleRateLimitBucketsLocked(cutoff);
                }

                queue = new Queue<DateTime>();
                _rateLimitByPid[pid] = queue;
            }

            while (queue.Count > 0 && queue.Peek() < cutoff)
            {
                queue.Dequeue();
            }

            if (queue.Count >= RateLimitMaxRequests)
            {
                return false;
            }

            queue.Enqueue(now);
            return true;
        }
    }

    private void PruneStaleRateLimitBucketsLocked(DateTime cutoff)
    {
        var stale = new List<int>();
        foreach ((int k, Queue<DateTime> q) in _rateLimitByPid)
        {
            while (q.Count > 0 && q.Peek() < cutoff)
            {
                q.Dequeue();
            }

            if (q.Count == 0)
            {
                stale.Add(k);
            }
        }

        foreach (int k in stale)
        {
            _rateLimitByPid.Remove(k);
        }
    }

    private StudyBridgeResponse BuildPolicyResponse(
        bool ok,
        KidStudyEffectivePolicy policy,
        string reasonCode,
        bool includeCapabilities = false) => new()
    {
        Ok = ok,
        Version = KidGuardConstants.AppVersion,
        ProtocolVersion = 2,
        SupportedProtocolVersions = includeCapabilities ? SupportedProtocols : null,
        EffectiveState = KidStudySessionManager.ToProtocolStateName(policy.EffectiveState),
        AiBlockActive = policy.BlockExternalAi,
        InternalAiDecision = policy.InternalAiDecision,
        RequiresKidStudyProtocolV2 = policy.RequiresKidStudyProtocolV2,
        ConnectionUnstable = policy.ConnectionUnstable,
        ActiveSessionCount = policy.ActiveSessionCount,
        ReasonCode = reasonCode
    };

    private StudyBridgeResponse BuildErrorResponse(string message, string reasonCode)
    {
        KidStudyEffectivePolicy policy = _getEffectivePolicy();
        return new StudyBridgeResponse
        {
            Ok = false,
            Version = KidGuardConstants.AppVersion,
            ProtocolVersion = 2,
            EffectiveState = KidStudySessionManager.ToProtocolStateName(policy.EffectiveState),
            AiBlockActive = policy.BlockExternalAi,
            InternalAiDecision = policy.InternalAiDecision,
            ReasonCode = reasonCode,
            Error = message
        };
    }

    private static string? ExtractRunIdFromEventKey(string? eventKey)
    {
        if (string.IsNullOrWhiteSpace(eventKey))
        {
            return null;
        }

        string trimmed = eventKey.Trim();
        return trimmed.StartsWith("run:", StringComparison.OrdinalIgnoreCase) && trimmed.Length > 4
            ? trimmed[4..]
            : null;
    }

    private static async Task WriteResponseAsync(
        NamedPipeServerStream pipe,
        StudyBridgeResponse response,
        CancellationToken ct)
    {
        using var writeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        writeCts.CancelAfter(WriteTimeout);
        string json = JsonSerializer.Serialize(response, JsonOptions);
        using var writer = new StreamWriter(pipe, Utf8NoBom, bufferSize: 4096, leaveOpen: true);
        await writer.WriteLineAsync(json.AsMemory(), writeCts.Token).ConfigureAwait(false);
        await writer.FlushAsync(writeCts.Token).ConfigureAwait(false);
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
