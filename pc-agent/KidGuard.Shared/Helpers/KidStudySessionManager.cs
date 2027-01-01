namespace KidGuard.Shared.Helpers;

/// <summary>
/// Explicit KidStudy session states managed by KidGuard (KG-AI-03).
/// </summary>
public enum KidStudySessionState
{
    Inactive = 0,
    StudyOpen = 1,
    GuidedLearning = 2,
    IndependentPractice = 3,
    ExamActive = 4,
    PostSubmission = 5,
    ParentReview = 6,
    UnknownProtected = 7,
    SessionExpired = 8
}

/// <summary>
/// Policy governing KidStudy's own internal tutor/AI capability for the current session state (KG-AI-03 & KG-AI-07).
/// External AI is ALWAYS blocked for every state except <see cref="KidStudySessionState.Inactive"/>.
/// </summary>
public enum KidStudyInternalAiPolicy
{
    DefaultParentPolicy = 0,
    Blocked = 1,
    LimitedGuided = 2,
    ReviewCommentOnly = 3,
    ParentVerifiedOnly = 4
}

/// <summary>
/// Aggregated effective KidStudy AI policy across all active windows/sessions (strictest-policy-wins).
/// </summary>
public sealed record KidStudyEffectivePolicy(
    KidStudySessionState EffectiveState,
    bool BlockExternalAi,
    KidStudyInternalAiPolicy InternalAiPolicy,
    string InternalAiDecision,
    bool ConnectionUnstable,
    int ActiveSessionCount,
    string? StrictestSessionId,
    bool RequiresKidStudyProtocolV2,
    string ReasonCode);

/// <summary>
/// Normalized event submitted over Named Pipe (v1 backward-compatible or v2 extended protocol).
/// </summary>
public sealed record KidStudySessionEvent(
    int ProtocolVersion,
    string SessionId,
    string? RunId,
    KidStudySessionState RequestedState,
    long SequenceNumber,
    string? EventId,
    bool IsHeartbeat,
    bool IsExplicitEnd,
    bool IsCompletionEvent,
    int CallerProcessId,
    int CallerWindowsSessionId,
    bool IsParentVerifiedOnService,
    string? ActivityMode = null);

/// <summary>
/// Result of applying a <see cref="KidStudySessionEvent"/> to <see cref="KidStudySessionManager"/>.
/// </summary>
public sealed record KidStudySessionUpdateResult(
    bool Accepted,
    string ReasonCode,
    bool TransitionedProtectionOn,
    bool TransitionedProtectionOff,
    KidStudyEffectivePolicy Policy);

/// <summary>
/// Non-destructive policy overlay composer (KG-AI-10).
/// Never mutates the parent's persisted blocked-services configuration.
/// </summary>
public static class EffectivePolicyComposer
{
    public static IReadOnlyList<string> ComposeBlockedServices(
        IEnumerable<string>? parentBlockedServices,
        IEnumerable<string>? existingScheduleRestrictions,
        bool kidStudyBlockExternalAi)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddRange(IEnumerable<string>? source)
        {
            if (source is null)
            {
                return;
            }

            foreach (string raw in source)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                string trimmed = raw.Trim();
                if (seen.Add(trimmed))
                {
                    result.Add(trimmed);
                }
            }
        }

        AddRange(parentBlockedServices);
        AddRange(existingScheduleRestrictions);

        if (kidStudyBlockExternalAi && seen.Add(ServiceBlockCatalog.ServiceAiChat))
        {
            result.Add(ServiceBlockCatalog.ServiceAiChat);
        }

        return result;
    }
}

/// <summary>
/// Thread-safe, multi-session KidStudy protection state machine (KG-AI-03, KG-AI-04, KG-AI-07, KG-AI-08, KG-AI-09).
/// Supports backward-compatible v1 events (<c>exam_state</c>, <c>study_completed</c>) and extended v2 events
/// (<c>protocolVersion >= 2</c>, <c>sessionId</c>, <c>sequenceNumber</c>, <c>eventId</c>, <c>sessionState</c>).
/// </summary>
public sealed class KidStudySessionManager
{
    public const string PassiveProcessSessionId = "__passive_verified_kidstudy__";
    public const string LegacyV1ExamSessionId = "__v1_legacy_exam__";
    public const int MaxTrackedEventIds = 2048;
    public const int MaxTrackedClosedSessions = 512;
    public const int MaxConcurrentSessions = 64;

    public static readonly TimeSpan DefaultLeaseDuration = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan DefaultHeartbeatInterval = TimeSpan.FromSeconds(25);
    public static readonly TimeSpan DefaultExpiredFailsafeDuration = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan DefaultBackgroundGraceDuration = TimeSpan.FromSeconds(45);
    public static readonly TimeSpan DefaultClockJumpThreshold = TimeSpan.FromSeconds(120);

    private readonly TimeSpan _leaseDuration;
    private readonly TimeSpan _expiredFailsafeDuration;
    private readonly TimeSpan _backgroundGraceDuration;
    private readonly TimeSpan _clockJumpThreshold;
    private readonly object _syncLock = new();

    private readonly Dictionary<string, SessionRecord> _sessions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seenEventIds = new(StringComparer.Ordinal);
    private readonly Queue<string> _seenEventOrder = new();
    private readonly HashSet<string> _closedSessionIds = new(StringComparer.Ordinal);
    private readonly Queue<string> _closedSessionOrder = new();

    private DateTime _lastTickUtc = DateTime.MinValue;
    private bool _lastBlockExternalAi;

    public KidStudySessionManager(
        TimeSpan? leaseDuration = null,
        TimeSpan? expiredFailsafeDuration = null,
        TimeSpan? backgroundGraceDuration = null,
        TimeSpan? clockJumpThreshold = null)
    {
        _leaseDuration = leaseDuration is { TotalSeconds: > 0 } ? leaseDuration.Value : DefaultLeaseDuration;
        _expiredFailsafeDuration = expiredFailsafeDuration is { TotalSeconds: > 0 }
            ? expiredFailsafeDuration.Value
            : DefaultExpiredFailsafeDuration;
        _backgroundGraceDuration = backgroundGraceDuration is { TotalSeconds: > 0 }
            ? backgroundGraceDuration.Value
            : DefaultBackgroundGraceDuration;
        _clockJumpThreshold = clockJumpThreshold is { TotalSeconds: > 0 }
            ? clockJumpThreshold.Value
            : DefaultClockJumpThreshold;
    }

    public static KidStudySessionState ParseState(string? rawState, string? activityMode = null)
    {
        string normalized = (rawState ?? string.Empty).Trim().ToUpperInvariant().Replace('-', '_');
        if (normalized.Length == 0 && !string.IsNullOrWhiteSpace(activityMode))
        {
            normalized = activityMode.Trim().ToUpperInvariant().Replace('-', '_');
        }

        return normalized switch
        {
            "INACTIVE" or "NONE" or "CLOSED" or "ENDED" => KidStudySessionState.Inactive,
            "STUDY_OPEN" or "HOME" or "OPEN" => KidStudySessionState.StudyOpen,
            "GUIDED_LEARNING" or "STUDY" or "PRACTICE_GUIDED" or "GUIDED" => KidStudySessionState.GuidedLearning,
            "INDEPENDENT_PRACTICE" or "PRACTICE" or "DRILL" or "ERROR_DRILL" => KidStudySessionState.IndependentPractice,
            "EXAM_ACTIVE" or "EXAM" or "EXAM_INDEPENDENT" or "TIMED_EXAM" => KidStudySessionState.ExamActive,
            "POST_SUBMISSION" or "SUBMITTED" or "REPORT" or "REVIEW_RESULT" => KidStudySessionState.PostSubmission,
            "PARENT_REVIEW" or "GRADING" => KidStudySessionState.ParentReview,
            "SESSION_EXPIRED" or "EXPIRED" => KidStudySessionState.SessionExpired,
            _ => KidStudySessionState.UnknownProtected
        };
    }

    public static string ToProtocolStateName(KidStudySessionState state) => state switch
    {
        KidStudySessionState.Inactive => "INACTIVE",
        KidStudySessionState.StudyOpen => "STUDY_OPEN",
        KidStudySessionState.GuidedLearning => "GUIDED_LEARNING",
        KidStudySessionState.IndependentPractice => "INDEPENDENT_PRACTICE",
        KidStudySessionState.ExamActive => "EXAM_ACTIVE",
        KidStudySessionState.PostSubmission => "POST_SUBMISSION",
        KidStudySessionState.ParentReview => "PARENT_REVIEW",
        KidStudySessionState.UnknownProtected => "UNKNOWN_PROTECTED",
        KidStudySessionState.SessionExpired => "SESSION_EXPIRED",
        _ => "UNKNOWN_PROTECTED"
    };

    /// <summary>
    /// Evaluates the current aggregated policy snapshot without mutating state.
    /// </summary>
    public KidStudyEffectivePolicy GetEffectivePolicy(DateTime utcNow)
    {
        lock (_syncLock)
        {
            return ComputeEffectivePolicyLocked(utcNow);
        }
    }

    /// <summary>
    /// Applies a verified IPC event (v1 or v2) to the session table with strict transition,
    /// sequence-number, deduplication, and multi-session isolation rules.
    /// </summary>
    public KidStudySessionUpdateResult ApplyEvent(KidStudySessionEvent ev, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(ev);

        lock (_syncLock)
        {
            _lastTickUtc = utcNow;
            bool wasBlocking = _lastBlockExternalAi;

            string sessionId = NormalizeSessionId(ev.SessionId, ev.RunId, ev.ProtocolVersion);
            if (sessionId.Length == 0)
            {
                return BuildUpdateResultLocked(false, "INVALID_SESSION_ID", wasBlocking, utcNow);
            }

            // 1. Deduplicate by eventId (if supplied)
            string eventId = (ev.EventId ?? string.Empty).Trim();
            if (eventId.Length > 0 && _seenEventIds.Contains(eventId))
            {
                return BuildUpdateResultLocked(false, "DUPLICATE_EVENT", wasBlocking, utcNow);
            }

            // 2. Reject stale events targeting an already-closed v2 session (unless starting a brand new sessionId)
            if (ev.ProtocolVersion >= 2
                && !ev.IsCompletionEvent
                && _closedSessionIds.Contains(sessionId)
                && !_sessions.ContainsKey(sessionId))
            {
                return BuildUpdateResultLocked(false, "CLOSED_SESSION_EVENT", wasBlocking, utcNow);
            }

            // 3. Explicit end or completion of a specific session
            if (ev.IsExplicitEnd || ev.RequestedState == KidStudySessionState.Inactive)
            {
                if (ev.IsCompletionEvent && ev.ProtocolVersion == 1 && !string.IsNullOrWhiteSpace(ev.RunId))
                {
                    // Legacy v1 study_completed: only close matching runId or legacy v1 slot — NEVER close an unrelated concurrent exam!
                    bool closedMatching = false;
                    string runKey = $"run:{ev.RunId.Trim()}";
                    if (_sessions.Remove(runKey))
                    {
                        RememberClosedSessionLocked(runKey);
                        closedMatching = true;
                    }

                    if (_sessions.TryGetValue(LegacyV1ExamSessionId, out SessionRecord? legacyRec)
                        && (string.IsNullOrWhiteSpace(legacyRec.RunId)
                            || string.Equals(legacyRec.RunId, ev.RunId.Trim(), StringComparison.Ordinal)))
                    {
                        _sessions.Remove(LegacyV1ExamSessionId);
                        closedMatching = true;
                    }

                    RememberEventIdLocked(eventId);
                    return BuildUpdateResultLocked(
                        true,
                        closedMatching ? "SESSION_COMPLETED" : "COMPLETION_RECORDED_OTHER_SESSION_PRESERVED",
                        wasBlocking,
                        utcNow);
                }

                if (_sessions.TryGetValue(sessionId, out SessionRecord? existingToClose))
                {
                    if (ev.SequenceNumber > 0 && ev.SequenceNumber <= existingToClose.LastSequenceNumber)
                    {
                        return BuildUpdateResultLocked(false, "OUT_OF_ORDER_SEQUENCE", wasBlocking, utcNow);
                    }

                    _sessions.Remove(sessionId);
                    if (ev.ProtocolVersion >= 2)
                    {
                        RememberClosedSessionLocked(sessionId);
                    }
                }

                RememberEventIdLocked(eventId);
                return BuildUpdateResultLocked(true, "SESSION_ENDED", wasBlocking, utcNow);
            }

            // 4. Cap concurrent sessions to prevent memory abuse
            if (!_sessions.ContainsKey(sessionId) && _sessions.Count >= MaxConcurrentSessions)
            {
                PruneOldestExpiredLocked(utcNow);
                if (_sessions.Count >= MaxConcurrentSessions)
                {
                    return BuildUpdateResultLocked(false, "SESSION_LIMIT_REACHED", wasBlocking, utcNow);
                }
            }

            // 5. Validate requested state & enforce transition guards
            KidStudySessionState targetState = ev.RequestedState;
            string reason = "STATE_UPDATED";

            // Client can NEVER self-assert parent review authority without service-side verification (KG-AI-08)
            if (targetState == KidStudySessionState.ParentReview && !ev.IsParentVerifiedOnService)
            {
                targetState = KidStudySessionState.UnknownProtected;
                reason = "PARENT_AUTHORITY_NOT_VERIFIED";
            }

            if (_sessions.TryGetValue(sessionId, out SessionRecord? existing))
            {
                if (ev.SequenceNumber > 0 && ev.SequenceNumber <= existing.LastSequenceNumber)
                {
                    return BuildUpdateResultLocked(false, "OUT_OF_ORDER_SEQUENCE", wasBlocking, utcNow);
                }

                // Prevent invalid direct downgrade from EXAM_ACTIVE to any state that grants internal AI (KG-AI-03)
                if (existing.State == KidStudySessionState.ExamActive
                    && !ev.IsHeartbeat
                    && targetState is KidStudySessionState.GuidedLearning or KidStudySessionState.StudyOpen or KidStudySessionState.ParentReview)
                {
                    // Keep EXAM_ACTIVE enforced and extend lease rather than weakening protection!
                    existing.LeaseExpiresUtc = utcNow + _leaseDuration;
                    existing.LastSeenUtc = utcNow;
                    existing.ConnectionUnstable = false;
                    if (ev.SequenceNumber > 0)
                    {
                        existing.LastSequenceNumber = ev.SequenceNumber;
                    }

                    RememberEventIdLocked(eventId);
                    return BuildUpdateResultLocked(false, "INVALID_EXAM_DOWNGRADE", wasBlocking, utcNow);
                }

                // Heartbeat keeps current state (or recovers from SessionExpired back to previous verified state)
                if (ev.IsHeartbeat)
                {
                    if (existing.State == KidStudySessionState.SessionExpired)
                    {
                        existing.State = existing.LastStableState;
                        existing.ExpiredAtUtc = null;
                    }

                    existing.ConnectionUnstable = false;
                    existing.LastSeenUtc = utcNow;
                    existing.LeaseExpiresUtc = utcNow + _leaseDuration;
                    if (ev.SequenceNumber > 0)
                    {
                        existing.LastSequenceNumber = ev.SequenceNumber;
                    }

                    RememberEventIdLocked(eventId);
                    return BuildUpdateResultLocked(true, "HEARTBEAT_RENEWED", wasBlocking, utcNow);
                }

                existing.State = targetState;
                if (targetState != KidStudySessionState.SessionExpired)
                {
                    existing.LastStableState = targetState;
                    existing.ExpiredAtUtc = null;
                }

                existing.ProtocolVersion = Math.Max(existing.ProtocolVersion, ev.ProtocolVersion);
                existing.RunId = string.IsNullOrWhiteSpace(ev.RunId) ? existing.RunId : ev.RunId.Trim();
                existing.CallerProcessId = ev.CallerProcessId > 0 ? ev.CallerProcessId : existing.CallerProcessId;
                existing.CallerWindowsSessionId = ev.CallerWindowsSessionId > 0
                    ? ev.CallerWindowsSessionId
                    : existing.CallerWindowsSessionId;
                existing.IsParentVerifiedOnService = ev.IsParentVerifiedOnService;
                existing.ConnectionUnstable = false;
                existing.LastSeenUtc = utcNow;
                existing.LeaseExpiresUtc = utcNow + _leaseDuration;
                if (ev.SequenceNumber > 0)
                {
                    existing.LastSequenceNumber = ev.SequenceNumber;
                }

                RememberEventIdLocked(eventId);
                return BuildUpdateResultLocked(true, reason, wasBlocking, utcNow);
            }

            // New session entry
            var created = new SessionRecord
            {
                SessionId = sessionId,
                RunId = string.IsNullOrWhiteSpace(ev.RunId) ? null : ev.RunId.Trim(),
                ProtocolVersion = Math.Max(1, ev.ProtocolVersion),
                State = targetState,
                LastStableState = targetState == KidStudySessionState.SessionExpired
                    ? KidStudySessionState.UnknownProtected
                    : targetState,
                LastSequenceNumber = Math.Max(0, ev.SequenceNumber),
                CallerProcessId = ev.CallerProcessId,
                CallerWindowsSessionId = ev.CallerWindowsSessionId,
                IsParentVerifiedOnService = ev.IsParentVerifiedOnService,
                StartedUtc = utcNow,
                LastSeenUtc = utcNow,
                LeaseExpiresUtc = utcNow + _leaseDuration,
                ConnectionUnstable = false
            };

            _sessions[sessionId] = created;
            // Remove passive placeholder when a real authenticated IPC session takes over
            _sessions.Remove(PassiveProcessSessionId);
            RememberEventIdLocked(eventId);

            return BuildUpdateResultLocked(true, reason, wasBlocking, utcNow);
        }
    }

    /// <summary>
    /// Reconciles active sessions against lease expiry, Windows Sleep/Wake clock jumps,
    /// and actual verified KidStudy OS process state (KG-AI-09).
    /// </summary>
    public KidStudySessionUpdateResult Reconcile(DateTime utcNow, KidStudyProcessSnapshot? liveProbe)
    {
        KidStudyProcessSnapshot probe = liveProbe ?? KidStudyProcessSnapshot.Empty;

        lock (_syncLock)
        {
            bool wasBlocking = _lastBlockExternalAi;
            bool clockJumped = _lastTickUtc != DateTime.MinValue
                && Math.Abs((utcNow - _lastTickUtc).TotalSeconds) >= _clockJumpThreshold.TotalSeconds;
            _lastTickUtc = utcNow;

            var toRemove = new List<string>();
            bool hasActiveIpcSession = false;

            foreach ((string id, SessionRecord rec) in _sessions)
            {
                if (string.Equals(id, PassiveProcessSessionId, StringComparison.Ordinal))
                {
                    continue;
                }

                // If Windows woke from Sleep/Hibernate (large clock jump) and KidStudy process is gone, clean up immediately.
                if (clockJumped && !probe.HasVerifiedKidStudyBackend)
                {
                    toRemove.Add(id);
                    continue;
                }

                // If the specific verified process owning this session is confirmed gone (crashed/closed), clean up!
                if (!probe.HasVerifiedKidStudyBackend)
                {
                    // Process crashed or closed cleanly: if lease expired or backend vanished after grace window -> release!
                    if (utcNow > rec.LeaseExpiresUtc || (utcNow - rec.LastSeenUtc) >= _backgroundGraceDuration)
                    {
                        toRemove.Add(id);
                        continue;
                    }

                    // Keep brief grace if IPC message arrived moments before probe saw process, but revoke internal AI immediately
                    rec.ConnectionUnstable = true;
                    if (rec.State != KidStudySessionState.SessionExpired)
                    {
                        rec.State = KidStudySessionState.SessionExpired;
                        rec.ExpiredAtUtc ??= utcNow;
                    }

                    hasActiveIpcSession = true;
                    continue;
                }

                // Backend IS still alive: check lease expiry
                if (utcNow > rec.LeaseExpiresUtc)
                {
                    rec.ConnectionUnstable = true;
                    rec.IsParentVerifiedOnService = false;
                    if (rec.State != KidStudySessionState.SessionExpired)
                    {
                        rec.State = KidStudySessionState.SessionExpired;
                        rec.ExpiredAtUtc = utcNow;
                    }

                    DateTime expiredSince = rec.ExpiredAtUtc ?? utcNow;
                    bool failsafeElapsed = (utcNow - expiredSince) >= _expiredFailsafeDuration;
                    bool idleBackgroundOnly = !probe.HasActiveUserWindow
                        && (utcNow - expiredSince) >= _backgroundGraceDuration;

                    if (failsafeElapsed || idleBackgroundOnly)
                    {
                        toRemove.Add(id);
                        continue;
                    }
                }

                hasActiveIpcSession = true;
            }

            foreach (string id in toRemove)
            {
                _sessions.Remove(id);
            }

            // Passive verified detection for v1 KidStudy or Service restart recovery:
            // Distinguish idle background tray vs active study session using probe.HasActiveUserWindow.
            if (!hasActiveIpcSession)
            {
                if (probe.HasVerifiedKidStudyBackend && probe.HasActiveUserWindow)
                {
                    if (!_sessions.TryGetValue(PassiveProcessSessionId, out SessionRecord? passive))
                    {
                        _sessions[PassiveProcessSessionId] = new SessionRecord
                        {
                            SessionId = PassiveProcessSessionId,
                            ProtocolVersion = 1,
                            State = KidStudySessionState.StudyOpen,
                            LastStableState = KidStudySessionState.StudyOpen,
                            StartedUtc = utcNow,
                            LastSeenUtc = utcNow,
                            LeaseExpiresUtc = utcNow + _leaseDuration,
                            CallerWindowsSessionId = probe.ActiveWindowsSessionId
                        };
                    }
                    else
                    {
                        passive.LastSeenUtc = utcNow;
                        passive.LeaseExpiresUtc = utcNow + _leaseDuration;
                        passive.State = KidStudySessionState.StudyOpen;
                        passive.ConnectionUnstable = false;
                    }
                }
                else
                {
                    // KidStudy closed or only idle in background without active study UI
                    _sessions.Remove(PassiveProcessSessionId);
                }
            }
            else
            {
                _sessions.Remove(PassiveProcessSessionId);
            }

            return BuildUpdateResultLocked(true, clockJumped ? "RECONCILED_CLOCK_JUMP" : "RECONCILED", wasBlocking, utcNow);
        }
    }

    /// <summary>
    /// Clears all KidStudy temporary sessions (e.g. parent maintenance unlock or service stop).
    /// </summary>
    public KidStudySessionUpdateResult ResetAll(DateTime utcNow, string reasonCode = "RESET")
    {
        lock (_syncLock)
        {
            bool wasBlocking = _lastBlockExternalAi;
            _sessions.Clear();
            return BuildUpdateResultLocked(true, reasonCode, wasBlocking, utcNow);
        }
    }

    public static KidStudyInternalAiPolicy MapInternalAiPolicy(
        KidStudySessionState state,
        int protocolVersion,
        bool isParentVerifiedOnService,
        bool connectionUnstable)
    {
        if (state == KidStudySessionState.Inactive)
        {
            return KidStudyInternalAiPolicy.DefaultParentPolicy;
        }

        // Unstable connection or unverified v1 protocol NEVER receives internal AI exemption (KG-AI-04, KG-AI-07, KG-AI-09)
        if (connectionUnstable || protocolVersion < 2)
        {
            return KidStudyInternalAiPolicy.Blocked;
        }

        return state switch
        {
            KidStudySessionState.GuidedLearning => KidStudyInternalAiPolicy.LimitedGuided,
            KidStudySessionState.PostSubmission => KidStudyInternalAiPolicy.ReviewCommentOnly,
            KidStudySessionState.ParentReview => isParentVerifiedOnService
                ? KidStudyInternalAiPolicy.ParentVerifiedOnly
                : KidStudyInternalAiPolicy.Blocked,
            _ => KidStudyInternalAiPolicy.Blocked
        };
    }

    private KidStudySessionUpdateResult BuildUpdateResultLocked(
        bool accepted,
        string reasonCode,
        bool wasBlocking,
        DateTime utcNow)
    {
        KidStudyEffectivePolicy policy = ComputeEffectivePolicyLocked(utcNow);
        bool nowBlocking = policy.BlockExternalAi;
        _lastBlockExternalAi = nowBlocking;

        return new KidStudySessionUpdateResult(
            Accepted: accepted,
            ReasonCode: reasonCode,
            TransitionedProtectionOn: !wasBlocking && nowBlocking,
            TransitionedProtectionOff: wasBlocking && !nowBlocking,
            Policy: policy);
    }

    private KidStudyEffectivePolicy ComputeEffectivePolicyLocked(DateTime utcNow)
    {
        if (_sessions.Count == 0)
        {
            return new KidStudyEffectivePolicy(
                EffectiveState: KidStudySessionState.Inactive,
                BlockExternalAi: false,
                InternalAiPolicy: KidStudyInternalAiPolicy.DefaultParentPolicy,
                InternalAiDecision: "DEFAULT",
                ConnectionUnstable: false,
                ActiveSessionCount: 0,
                StrictestSessionId: null,
                RequiresKidStudyProtocolV2: false,
                ReasonCode: "NO_ACTIVE_SESSION");
        }

        SessionRecord? strictest = null;
        int highestRank = -1;
        bool anyUnstable = false;
        bool anyV1Only = false;
        KidStudyInternalAiPolicy strictestInternalAi = KidStudyInternalAiPolicy.ParentVerifiedOnly;
        bool anyBlocksInternal = false;

        foreach (SessionRecord rec in _sessions.Values)
        {
            int rank = GetStateStrictnessRank(rec.State);
            if (rank > highestRank)
            {
                highestRank = rank;
                strictest = rec;
            }

            if (rec.ConnectionUnstable || rec.State == KidStudySessionState.SessionExpired)
            {
                anyUnstable = true;
            }

            if (rec.ProtocolVersion < 2)
            {
                anyV1Only = true;
            }

            KidStudyInternalAiPolicy recInternal = MapInternalAiPolicy(
                rec.State,
                rec.ProtocolVersion,
                rec.IsParentVerifiedOnService,
                rec.ConnectionUnstable);

            if (recInternal == KidStudyInternalAiPolicy.Blocked)
            {
                anyBlocksInternal = true;
            }
            else if (GetInternalAiStrictnessRank(recInternal) > GetInternalAiStrictnessRank(strictestInternalAi))
            {
                strictestInternalAi = recInternal;
            }
        }

        KidStudySessionState effectiveState = strictest!.State;
        KidStudyInternalAiPolicy effectiveInternal = anyBlocksInternal
            ? KidStudyInternalAiPolicy.Blocked
            : strictestInternalAi;

        string decision = effectiveInternal switch
        {
            KidStudyInternalAiPolicy.LimitedGuided => "ALLOW_LOCAL_GUIDED",
            KidStudyInternalAiPolicy.ReviewCommentOnly => "ALLOW_LOCAL_REVIEW",
            KidStudyInternalAiPolicy.ParentVerifiedOnly => "ALLOW_PARENT_VERIFIED",
            _ => "DENY"
        };

        string reason = anyUnstable
            ? "CONNECTION_UNSTABLE_PROTECTED"
            : (anyV1Only ? "PROTOCOL_V1_EXTERNAL_BLOCK_ONLY" : "VERIFIED_POLICY_ACTIVE");

        return new KidStudyEffectivePolicy(
            EffectiveState: effectiveState,
            BlockExternalAi: true,
            InternalAiPolicy: effectiveInternal,
            InternalAiDecision: decision,
            ConnectionUnstable: anyUnstable,
            ActiveSessionCount: _sessions.Count,
            StrictestSessionId: strictest.SessionId,
            RequiresKidStudyProtocolV2: anyV1Only,
            ReasonCode: reason);
    }

    private static int GetStateStrictnessRank(KidStudySessionState state) => state switch
    {
        KidStudySessionState.ExamActive => 100,
        KidStudySessionState.UnknownProtected => 90,
        KidStudySessionState.IndependentPractice => 80,
        KidStudySessionState.SessionExpired => 70,
        KidStudySessionState.StudyOpen => 60,
        KidStudySessionState.ParentReview => 50,
        KidStudySessionState.PostSubmission => 40,
        KidStudySessionState.GuidedLearning => 30,
        KidStudySessionState.Inactive => 0,
        _ => 90
    };

    private static int GetInternalAiStrictnessRank(KidStudyInternalAiPolicy policy) => policy switch
    {
        KidStudyInternalAiPolicy.Blocked => 100,
        KidStudyInternalAiPolicy.ReviewCommentOnly => 60,
        KidStudyInternalAiPolicy.LimitedGuided => 40,
        KidStudyInternalAiPolicy.ParentVerifiedOnly => 20,
        KidStudyInternalAiPolicy.DefaultParentPolicy => 0,
        _ => 100
    };

    private static string NormalizeSessionId(string? sessionId, string? runId, int protocolVersion)
    {
        string sid = (sessionId ?? string.Empty).Trim();
        if (sid.Length > 0)
        {
            return sid.Length > 120 ? sid[..120] : sid;
        }

        string rid = (runId ?? string.Empty).Trim();
        if (rid.Length > 0)
        {
            return rid.Length > 100 ? $"run:{rid[..100]}" : $"run:{rid}";
        }

        return protocolVersion <= 1 ? LegacyV1ExamSessionId : string.Empty;
    }

    private void RememberEventIdLocked(string eventId)
    {
        if (eventId.Length == 0 || !_seenEventIds.Add(eventId))
        {
            return;
        }

        _seenEventOrder.Enqueue(eventId);
        while (_seenEventOrder.Count > MaxTrackedEventIds)
        {
            string oldest = _seenEventOrder.Dequeue();
            _seenEventIds.Remove(oldest);
        }
    }

    private void RememberClosedSessionLocked(string sessionId)
    {
        if (sessionId.Length == 0 || !_closedSessionIds.Add(sessionId))
        {
            return;
        }

        _closedSessionOrder.Enqueue(sessionId);
        while (_closedSessionOrder.Count > MaxTrackedClosedSessions)
        {
            string oldest = _closedSessionOrder.Dequeue();
            _closedSessionIds.Remove(oldest);
        }
    }

    private void PruneOldestExpiredLocked(DateTime utcNow)
    {
        string? oldestExpiredId = null;
        DateTime oldestSeen = DateTime.MaxValue;
        foreach ((string id, SessionRecord rec) in _sessions)
        {
            if (utcNow > rec.LeaseExpiresUtc && rec.LastSeenUtc < oldestSeen)
            {
                oldestSeen = rec.LastSeenUtc;
                oldestExpiredId = id;
            }
        }

        if (oldestExpiredId is not null)
        {
            _sessions.Remove(oldestExpiredId);
        }
    }

    private sealed class SessionRecord
    {
        public string SessionId { get; init; } = string.Empty;
        public string? RunId { get; set; }
        public int ProtocolVersion { get; set; } = 1;
        public KidStudySessionState State { get; set; } = KidStudySessionState.UnknownProtected;
        public KidStudySessionState LastStableState { get; set; } = KidStudySessionState.UnknownProtected;
        public long LastSequenceNumber { get; set; }
        public int CallerProcessId { get; set; }
        public int CallerWindowsSessionId { get; set; }
        public bool IsParentVerifiedOnService { get; set; }
        public bool ConnectionUnstable { get; set; }
        public DateTime StartedUtc { get; init; }
        public DateTime LastSeenUtc { get; set; }
        public DateTime LeaseExpiresUtc { get; set; }
        public DateTime? ExpiredAtUtc { get; set; }
    }
}
