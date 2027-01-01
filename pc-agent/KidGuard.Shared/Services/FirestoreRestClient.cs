using System.Collections;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Google.Cloud.Firestore;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;

namespace KidGuard.Shared.Services;

/// <summary>
/// Exception raised when a Firestore v1 REST API request fails.
/// </summary>
public sealed class FirestoreRestException : Exception
{
    public FirestoreRestException(
        HttpStatusCode statusCode,
        string? firestoreStatus,
        string message,
        string? rawBody = null)
        : base(message)
    {
        StatusCode = statusCode;
        FirestoreStatus = firestoreStatus ?? string.Empty;
        RawBody = rawBody;
    }

    public HttpStatusCode StatusCode { get; }

    public string FirestoreStatus { get; }

    public string? RawBody { get; }
}

/// <summary>
/// Outcome of an authenticated FCM push call to the Cloudflare Worker relay.
/// </summary>
public readonly record struct RelayPushResult(bool Sent, HttpStatusCode? StatusCode, string? ErrorDetail);

/// <summary>
/// Firestore v1 REST API and Cloudflare Worker FCM relay client for KidGuard Cloud Shared mode.
/// Operates solely with a Firebase user <c>idToken</c> (no <c>firebase-admin.json</c> required).
/// </summary>
public sealed class FirestoreRestClient : IDisposable
{
    private const int MaxRelayTitleLength = 160;
    private const int MaxRelayBodyLength = 500;
    private const int MaxRelayDataEntries = 12;
    private const int MaxRelayDataValueLength = 300;
    private const int DevicesPageSize = 100;

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private bool _disposed;

    public FirestoreRestClient(HttpClient? httpClient = null)
    {
        if (httpClient is null)
        {
            _httpClient = Ipv4HttpClientFactory.Create();
            _ownsHttpClient = true;
        }
        else
        {
            _httpClient = httpClient;
            _ownsHttpClient = false;
        }
    }

    /// <summary>
    /// Reads <c>config/global</c> (or <c>families/{uid}/config/global</c>) via Firestore REST API.
    /// Returns <c>null</c> if the document does not yet exist (HTTP 404).
    /// </summary>
    public async Task<GlobalConfig?> GetGlobalConfigAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);

        JsonDocument? doc = await GetDocumentRawAsync(
            projectId,
            idToken,
            pathProvider.GlobalConfigDocumentPath,
            cancellationToken).ConfigureAwait(false);

        if (doc is null)
        {
            return null;
        }

        using (doc)
        {
            Dictionary<string, object?> raw = ExtractDocumentFields(doc.RootElement);
            return MapToGlobalConfig(raw, out _);
        }
    }

    /// <summary>
    /// Reads <c>config/global</c> (or creates it with defaults if missing), and backfills any missing
    /// fields via <c>updateMask.fieldPaths</c> without overwriting parent-customized values.
    /// </summary>
    public async Task<GlobalConfig> CreateOrBackfillGlobalConfigAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);

        JsonDocument? doc = await GetDocumentRawAsync(
            projectId,
            idToken,
            pathProvider.GlobalConfigDocumentPath,
            cancellationToken).ConfigureAwait(false);

        if (doc is null)
        {
            GlobalConfig defaults = GlobalConfig.CreateDefault();
            Dictionary<string, object?> fullFields = ToFields(defaults);
            await PatchDocumentAsync(
                projectId,
                idToken,
                pathProvider.GlobalConfigDocumentPath,
                fullFields,
                requireExisting: false,
                updateMaskFieldPaths: null,
                deleteFieldPaths: null,
                cancellationToken).ConfigureAwait(false);
            return defaults;
        }

        using (doc)
        {
            Dictionary<string, object?> raw = ExtractDocumentFields(doc.RootElement);
            GlobalConfig config = MapToGlobalConfig(raw, out Dictionary<string, object?>? missingFields);
            if (missingFields is { Count: > 0 })
            {
                await PatchDocumentAsync(
                    projectId,
                    idToken,
                    pathProvider.GlobalConfigDocumentPath,
                    missingFields,
                    requireExisting: false,
                    updateMaskFieldPaths: missingFields.Keys.ToArray(),
                    deleteFieldPaths: null,
                    cancellationToken).ConfigureAwait(false);
            }

            return config;
        }
    }

    /// <summary>
    /// Merge-patches specific fields on <c>config/global</c> (or <c>families/{uid}/config/global</c>)
    /// using <c>updateMask.fieldPaths</c>.
    /// </summary>
    public Task<bool> PatchGlobalConfigFieldsAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        IDictionary<string, object?> fields,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Count == 0)
        {
            return Task.FromResult(true);
        }

        return PatchDocumentAsync(
            projectId,
            idToken,
            pathProvider.GlobalConfigDocumentPath,
            fields,
            requireExisting: false,
            updateMaskFieldPaths: fields.Keys.ToArray(),
            deleteFieldPaths: null,
            cancellationToken);
    }

    /// <summary>
    /// Lists all registered device documents under <c>devices</c> (or <c>families/{uid}/devices</c>).
    /// </summary>
    public async Task<List<DeviceStatus>> GetAllDevicesAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);

        var devices = new List<DeviceStatus>();
        string baseUrl = BuildDocumentUrl(projectId, pathProvider.DevicesCollectionPath);
        string? pageToken = null;

        do
        {
            string url = string.IsNullOrEmpty(pageToken)
                ? $"{baseUrl}?pageSize={DevicesPageSize}"
                : $"{baseUrl}?pageSize={DevicesPageSize}&pageToken={Uri.EscapeDataString(pageToken)}";

            using HttpResponseMessage response = await SendAuthenticatedJsonAsync(
                HttpMethod.Get,
                url,
                idToken,
                jsonPayload: null,
                cancellationToken).ConfigureAwait(false);

            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                break;
            }

            EnsureSuccess(response.StatusCode, body);

            using JsonDocument doc = JsonDocument.Parse(body);
            JsonElement root = doc.RootElement;
            if (root.TryGetProperty("documents", out JsonElement docsEl) && docsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in docsEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    string docId = ExtractDocumentId(item.TryGetProperty("name", out JsonElement nameEl) ? nameEl.GetString() : null);
                    Dictionary<string, object?> raw = ExtractDocumentFields(item);
                    DeviceStatus status = MapToDeviceStatus(docId, raw);
                    if (string.IsNullOrWhiteSpace(status.DeviceName))
                    {
                        status.DeviceName = status.DeviceId;
                    }

                    devices.Add(status);
                }
            }

            pageToken = root.TryGetProperty("nextPageToken", out JsonElement nextEl) && nextEl.ValueKind == JsonValueKind.String
                ? nextEl.GetString()
                : null;
        }
        while (!string.IsNullOrWhiteSpace(pageToken));

        return devices
            .OrderBy(d => d.DeviceName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Reads a single device document by <paramref name="deviceId"/>, returning <c>null</c> if deleted/missing (HTTP 404).
    /// </summary>
    public async Task<DeviceStatus?> GetDeviceAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        string deviceId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return null;
        }

        string path = pathProvider.GetDeviceDocumentPath(deviceId);
        JsonDocument? doc = await GetDocumentRawAsync(projectId, idToken, path, cancellationToken).ConfigureAwait(false);
        if (doc is null)
        {
            return null;
        }

        using (doc)
        {
            string docId = ExtractDocumentId(doc.RootElement.TryGetProperty("name", out JsonElement nameEl) ? nameEl.GetString() : null);
            if (string.IsNullOrWhiteSpace(docId))
            {
                docId = deviceId.Trim();
            }

            Dictionary<string, object?> raw = ExtractDocumentFields(doc.RootElement);
            return MapToDeviceStatus(docId, raw);
        }
    }

    /// <summary>
    /// Updates or creates a device document using <c>?updateMask.fieldPaths=...</c> so parent-edited fields
    /// (curfew, schedules, rewardBankMinutes, deviceName, quotas) are never clobbered.
    /// Returns <c>false</c> when <paramref name="requireExisting"/> is true and the document no longer exists remotely.
    /// </summary>
    public Task<bool> UpsertDeviceAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        string deviceId,
        IDictionary<string, object?> fields,
        bool requireExisting = false,
        IReadOnlyCollection<string>? updateMaskFieldPaths = null,
        IReadOnlyCollection<string>? deleteFieldPaths = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);
        ArgumentNullException.ThrowIfNull(fields);

        string path = pathProvider.GetDeviceDocumentPath(deviceId);
        IReadOnlyCollection<string> mask = updateMaskFieldPaths is { Count: > 0 }
            ? updateMaskFieldPaths
            : BuildCombinedMask(fields.Keys, deleteFieldPaths);

        return PatchDocumentAsync(
            projectId,
            idToken,
            path,
            fields,
            requireExisting,
            mask,
            deleteFieldPaths,
            cancellationToken);
    }

    /// <summary>
    /// Upserts a full <see cref="DeviceStatus"/> or telemetry-only fields with <c>?updateMask.fieldPaths=...</c>.
    /// </summary>
    public Task<bool> UpsertDeviceAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        DeviceStatus device,
        bool telemetryOnly = true,
        bool requireExisting = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);
        ArgumentNullException.ThrowIfNull(device);

        Dictionary<string, object?> fields = telemetryOnly
            ? ToTelemetryFields(device)
            : ToFullDeviceFields(device);

        return UpsertDeviceAsync(
            projectId,
            idToken,
            pathProvider,
            device.DeviceId,
            fields,
            requireExisting: requireExisting,
            updateMaskFieldPaths: telemetryOnly ? fields.Keys.ToArray() : null,
            deleteFieldPaths: null,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Queries <c>devices/{deviceId}/commands</c> where <c>status == "PENDING"</c> via Firestore <c>:runQuery</c>.
    /// </summary>
    public async Task<List<DeviceCommand>> GetPendingCommandsAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        string deviceId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return [];
        }

        string parentUrl = BuildDocumentUrl(projectId, pathProvider.GetDeviceDocumentPath(deviceId));
        string url = $"{parentUrl}:runQuery";

        var queryPayload = new JsonObject
        {
            ["structuredQuery"] = new JsonObject
            {
                ["from"] = new JsonArray
                {
                    new JsonObject { ["collectionId"] = KidGuardConstants.CommandsSubcollection }
                },
                ["where"] = new JsonObject
                {
                    ["fieldFilter"] = new JsonObject
                    {
                        ["field"] = new JsonObject { ["fieldPath"] = "status" },
                        ["op"] = "EQUAL",
                        ["value"] = new JsonObject { ["stringValue"] = KidGuardConstants.CommandStatusPending }
                    }
                }
            }
        };

        using HttpResponseMessage response = await SendAuthenticatedJsonAsync(
            HttpMethod.Post,
            url,
            idToken,
            queryPayload.ToJsonString(),
            cancellationToken).ConfigureAwait(false);

        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return [];
        }

        EnsureSuccess(response.StatusCode, body);

        var commands = new List<DeviceCommand>();
        using JsonDocument doc = JsonDocument.Parse(body);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return commands;
        }

        foreach (JsonElement entry in doc.RootElement.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object
                || !entry.TryGetProperty("document", out JsonElement docEl)
                || docEl.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            string cmdId = ExtractDocumentId(docEl.TryGetProperty("name", out JsonElement nameEl) ? nameEl.GetString() : null);
            Dictionary<string, object?> raw = ExtractDocumentFields(docEl);
            commands.Add(MapToDeviceCommand(cmdId, raw));
        }

        return commands;
    }

    /// <summary>
    /// Marks <c>devices/{deviceId}/commands/{commandId}.status = "DONE"</c> using <c>updateMask.fieldPaths=status</c>.
    /// Ignores HTTP 404 if the command/device document was concurrently deleted.
    /// </summary>
    public async Task MarkCommandDoneAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        string deviceId,
        string commandId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);
        if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(commandId))
        {
            return;
        }

        string path = pathProvider.GetDeviceCommandDocumentPath(deviceId, commandId);
        var fields = new Dictionary<string, object?>
        {
            ["status"] = KidGuardConstants.CommandStatusDone
        };

        await PatchDocumentAsync(
            projectId,
            idToken,
            path,
            fields,
            requireExisting: true,
            updateMaskFieldPaths: ["status"],
            deleteFieldPaths: null,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Appends a new document with auto-generated ID to <c>blocked_logs</c> (or <c>families/{uid}/blocked_logs</c>).
    /// </summary>
    public async Task AddBlockedLogAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        BlockedLog log,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);
        ArgumentNullException.ThrowIfNull(log);

        string url = BuildDocumentUrl(projectId, pathProvider.BlockedLogsCollectionPath);
        var payload = new JsonObject
        {
            ["fields"] = ToFirestoreFields(ToFields(log))
        };

        using HttpResponseMessage response = await SendAuthenticatedJsonAsync(
            HttpMethod.Post,
            url,
            idToken,
            payload.ToJsonString(),
            cancellationToken).ConfigureAwait(false);

        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response.StatusCode, body);
    }

    /// <summary>
    /// Sends an authenticated FCM notification via the Cloudflare Worker relay (<c>POST /send-push</c>).
    /// Never throws on network/relay errors (non-fatal), returning a <see cref="RelayPushResult"/> for diagnostics or 401 token refresh retry.
    /// </summary>
    public async Task<RelayPushResult> SendPushViaRelayAsync(
        string? pushRelayUrl,
        string? idToken,
        string title,
        string body,
        Dictionary<string, string>? data = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(pushRelayUrl)
            || string.IsNullOrWhiteSpace(idToken)
            || !CloudDefaults.IsValidHttpUrl(pushRelayUrl))
        {
            return new RelayPushResult(false, null, "Push relay URL or idToken not configured.");
        }

        string endpoint = ResolveRelaySendPushUrl(pushRelayUrl);
        string safeTitle = TruncateString(string.IsNullOrWhiteSpace(title) ? "KidGuard" : title.Trim(), MaxRelayTitleLength);
        string safeBody = TruncateString(string.IsNullOrWhiteSpace(body) ? safeTitle : body.Trim(), MaxRelayBodyLength);

        var bodyObj = new JsonObject
        {
            ["title"] = safeTitle,
            ["body"] = safeBody
        };

        if (data is { Count: > 0 })
        {
            var dataObj = new JsonObject();
            int count = 0;
            foreach ((string key, string val) in data)
            {
                if (count >= MaxRelayDataEntries)
                {
                    break;
                }

                string cleanKey = key?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(cleanKey))
                {
                    continue;
                }

                string cleanVal = TruncateString(val ?? string.Empty, MaxRelayDataValueLength);
                dataObj[cleanKey] = cleanVal;
                count++;
            }

            if (dataObj.Count > 0)
            {
                bodyObj["data"] = dataObj;
            }
        }

        try
        {
            using HttpResponseMessage response = await SendAuthenticatedJsonAsync(
                HttpMethod.Post,
                endpoint,
                idToken,
                bodyObj.ToJsonString(),
                cancellationToken).ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                return new RelayPushResult(true, response.StatusCode, null);
            }

            string errText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return new RelayPushResult(false, response.StatusCode, errText);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new RelayPushResult(false, null, ex.Message);
        }
    }

    // -------------------------------------------------------------------------
    // Firestore v1 REST JSON Value Codec
    // -------------------------------------------------------------------------

    /// <summary>
    /// Converts a CLR value (primitive, null, Timestamp, DateTime, dictionary, list, or KidGuard model)
    /// into a Firestore v1 REST <c>Value</c> JSON object.
    /// </summary>
    public static JsonObject ToFirestoreValue(object? value)
    {
        switch (value)
        {
            case null:
                return new JsonObject { ["nullValue"] = null };

            case bool b:
                return new JsonObject { ["booleanValue"] = b };

            case int i:
                return new JsonObject { ["integerValue"] = i.ToString(CultureInfo.InvariantCulture) };

            case long l:
                return new JsonObject { ["integerValue"] = l.ToString(CultureInfo.InvariantCulture) };

            case short s:
                return new JsonObject { ["integerValue"] = s.ToString(CultureInfo.InvariantCulture) };

            case byte bt:
                return new JsonObject { ["integerValue"] = bt.ToString(CultureInfo.InvariantCulture) };

            case sbyte sb:
                return new JsonObject { ["integerValue"] = sb.ToString(CultureInfo.InvariantCulture) };

            case uint ui:
                return new JsonObject { ["integerValue"] = ui.ToString(CultureInfo.InvariantCulture) };

            case ushort us:
                return new JsonObject { ["integerValue"] = us.ToString(CultureInfo.InvariantCulture) };

            case double d:
                return new JsonObject { ["doubleValue"] = d };

            case float f:
                return new JsonObject { ["doubleValue"] = (double)f };

            case decimal m:
                return new JsonObject { ["doubleValue"] = (double)m };

            case string str:
                return new JsonObject { ["stringValue"] = str };

            case Timestamp ts:
                return new JsonObject { ["timestampValue"] = FormatRfc3339Utc(ts.ToDateTime()) };

            case DateTime dt:
                return new JsonObject { ["timestampValue"] = FormatRfc3339Utc(dt) };

            case DateTimeOffset dto:
                return new JsonObject { ["timestampValue"] = FormatRfc3339Utc(dto.UtcDateTime) };

            case BlocklistSource bs:
                return ToFirestoreValue(new Dictionary<string, object?>
                {
                    ["category"] = bs.Category ?? string.Empty,
                    ["url"] = bs.Url ?? string.Empty
                });

            case FocusScheduleItem fsi:
                return ToFirestoreValue(new Dictionary<string, object?>
                {
                    ["id"] = fsi.Id ?? string.Empty,
                    ["name"] = fsi.Name ?? string.Empty,
                    ["daysOfWeek"] = fsi.DaysOfWeek ?? [],
                    ["startTime"] = fsi.StartTime ?? string.Empty,
                    ["endTime"] = fsi.EndTime ?? string.Empty,
                    ["enabled"] = fsi.Enabled
                });

            case WeeklyDigest wd:
            {
                var map = new Dictionary<string, object?>
                {
                    ["weekLabel"] = wd.WeekLabel ?? string.Empty,
                    ["totalActiveMinutes"] = wd.TotalActiveMinutes,
                    ["diffPercent"] = wd.DiffPercent,
                    ["rewardBankMinutes"] = wd.RewardBankMinutes,
                    ["blockedCount"] = wd.BlockedCount,
                    ["securityAlertCount"] = wd.SecurityAlertCount
                };
                if (wd.GeneratedAt.HasValue)
                {
                    map["generatedAt"] = wd.GeneratedAt.Value;
                }
                return ToFirestoreValue(map);
            }

            case DailyHistoryEntry dhe:
            {
                var map = new Dictionary<string, object?>
                {
                    ["activeSeconds"] = dhe.ActiveSeconds,
                    ["blockedCount"] = dhe.BlockedCount
                };
                if (dhe.AppUsage is { Count: > 0 })
                {
                    map["appUsage"] = dhe.AppUsage;
                }
                return ToFirestoreValue(map);
            }

            case TodayOverride tov:
            {
                var map = new Dictionary<string, object?>
                {
                    ["date"] = tov.Date ?? string.Empty,
                    ["extraQuotaMinutes"] = tov.ExtraQuotaMinutes,
                    ["bedtimeExtensionMinutes"] = tov.BedtimeExtensionMinutes,
                    ["disableBedtimeToday"] = tov.DisableBedtimeToday
                };
                if (tov.UpdatedBy is not null)
                {
                    map["updatedBy"] = tov.UpdatedBy;
                }
                return ToFirestoreValue(map);
            }

            case ApprovalRequest ar:
            {
                var map = new Dictionary<string, object?>
                {
                    ["requestId"] = ar.RequestId ?? string.Empty,
                    ["type"] = ar.Type ?? string.Empty,
                    ["target"] = ar.Target ?? string.Empty,
                    ["status"] = string.IsNullOrWhiteSpace(ar.Status) ? ApprovalRequest.StatusPending : ar.Status
                };
                if (ar.FileSha256 is not null)
                {
                    map["fileSha256"] = ar.FileSha256;
                }
                if (ar.Reason is not null)
                {
                    map["reason"] = ar.Reason;
                }
                if (ar.CreatedAtUtc.HasValue)
                {
                    map["createdAtUtc"] = ar.CreatedAtUtc.Value;
                }
                if (ar.ResolvedBy is not null)
                {
                    map["resolvedBy"] = ar.ResolvedBy;
                }
                if (ar.ResolvedAtUtc.HasValue)
                {
                    map["resolvedAtUtc"] = ar.ResolvedAtUtc.Value;
                }
                return ToFirestoreValue(map);
            }

            case IDictionary dict:
            {
                var fieldsObj = new JsonObject();
                foreach (DictionaryEntry entry in dict)
                {
                    string key = Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? string.Empty;
                    if (!string.IsNullOrEmpty(key))
                    {
                        fieldsObj[key] = ToFirestoreValue(entry.Value);
                    }
                }

                return new JsonObject
                {
                    ["mapValue"] = new JsonObject
                    {
                        ["fields"] = fieldsObj
                    }
                };
            }

            case IEnumerable enumerable:
            {
                var arrayValues = new JsonArray();
                foreach (object? item in enumerable)
                {
                    arrayValues.Add(ToFirestoreValue(item));
                }

                return new JsonObject
                {
                    ["arrayValue"] = new JsonObject
                    {
                        ["values"] = arrayValues
                    }
                };
            }

            default:
            {
                var objectMap = new JsonObject();
                foreach (PropertyInfo prop in value.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (!prop.CanRead || prop.GetIndexParameters().Length > 0)
                    {
                        continue;
                    }

                    if (prop.GetCustomAttribute<FirestoreDocumentIdAttribute>() is not null)
                    {
                        continue;
                    }

                    string? fieldName = prop.GetCustomAttribute<FirestorePropertyAttribute>()?.Name
                        ?? prop.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name;
                    if (string.IsNullOrWhiteSpace(fieldName))
                    {
                        continue;
                    }

                    objectMap[fieldName] = ToFirestoreValue(prop.GetValue(value));
                }

                return new JsonObject
                {
                    ["mapValue"] = new JsonObject
                    {
                        ["fields"] = objectMap
                    }
                };
            }
        }
    }

    /// <summary>
    /// Serializes a dictionary of CLR field values into a Firestore v1 REST <c>fields</c> <see cref="JsonObject"/>.
    /// </summary>
    public static JsonObject ToFirestoreFields(IDictionary<string, object?> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var fieldsObj = new JsonObject();
        foreach ((string key, object? val) in fields)
        {
            if (!string.IsNullOrWhiteSpace(key))
            {
                fieldsObj[key] = ToFirestoreValue(val);
            }
        }

        return fieldsObj;
    }

    /// <summary>
    /// Deserializes a Firestore v1 REST <c>fields</c> JSON object into a CLR dictionary
    /// (<c>long</c>, <c>double</c>, <c>bool</c>, <c>string</c>, <c>Timestamp</c>, <c>List&lt;object?&gt;</c>, <c>Dictionary&lt;string, object?&gt;</c>, <c>null</c>).
    /// </summary>
    public static Dictionary<string, object?> FromFirestoreFields(JsonElement fieldsElement)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (fieldsElement.ValueKind != JsonValueKind.Object)
        {
            return result;
        }

        foreach (JsonProperty prop in fieldsElement.EnumerateObject())
        {
            result[prop.Name] = FromFirestoreValue(prop.Value);
        }

        return result;
    }

    /// <summary>
    /// Deserializes a single Firestore v1 REST <c>Value</c> JSON element into its CLR equivalent.
    /// </summary>
    public static object? FromFirestoreValue(JsonElement valueElement)
    {
        if (valueElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (valueElement.TryGetProperty("nullValue", out _))
        {
            return null;
        }

        if (valueElement.TryGetProperty("booleanValue", out JsonElement boolEl))
        {
            return boolEl.ValueKind == JsonValueKind.True;
        }

        if (valueElement.TryGetProperty("integerValue", out JsonElement intEl))
        {
            if (intEl.ValueKind == JsonValueKind.Number && intEl.TryGetInt64(out long numInt))
            {
                return numInt;
            }

            if (intEl.ValueKind == JsonValueKind.String
                && long.TryParse(intEl.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsedInt))
            {
                return parsedInt;
            }

            return 0L;
        }

        if (valueElement.TryGetProperty("doubleValue", out JsonElement dblEl))
        {
            if (dblEl.ValueKind == JsonValueKind.Number && dblEl.TryGetDouble(out double numDbl))
            {
                return numDbl;
            }

            if (dblEl.ValueKind == JsonValueKind.String
                && double.TryParse(dblEl.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedDbl))
            {
                return parsedDbl;
            }

            return 0.0;
        }

        if (valueElement.TryGetProperty("stringValue", out JsonElement strEl))
        {
            return strEl.ValueKind == JsonValueKind.String ? strEl.GetString() ?? string.Empty : string.Empty;
        }

        if (valueElement.TryGetProperty("timestampValue", out JsonElement tsEl))
        {
            string? raw = tsEl.ValueKind == JsonValueKind.String ? tsEl.GetString() : null;
            if (!string.IsNullOrWhiteSpace(raw)
                && DateTimeOffset.TryParse(
                    raw,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out DateTimeOffset dto))
            {
                return Timestamp.FromDateTime(dto.UtcDateTime);
            }

            return null;
        }

        if (valueElement.TryGetProperty("arrayValue", out JsonElement arrObj))
        {
            var list = new List<object?>();
            if (arrObj.ValueKind == JsonValueKind.Object
                && arrObj.TryGetProperty("values", out JsonElement valuesEl)
                && valuesEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in valuesEl.EnumerateArray())
                {
                    list.Add(FromFirestoreValue(item));
                }
            }

            return list;
        }

        if (valueElement.TryGetProperty("mapValue", out JsonElement mapObj))
        {
            if (mapObj.ValueKind == JsonValueKind.Object
                && mapObj.TryGetProperty("fields", out JsonElement fieldsEl)
                && fieldsEl.ValueKind == JsonValueKind.Object)
            {
                return FromFirestoreFields(fieldsEl);
            }

            return new Dictionary<string, object?>(StringComparer.Ordinal);
        }

        if (valueElement.TryGetProperty("referenceValue", out JsonElement refEl))
        {
            return refEl.GetString();
        }

        if (valueElement.TryGetProperty("bytesValue", out JsonElement bytesEl))
        {
            return bytesEl.GetString();
        }

        return null;
    }

    // -------------------------------------------------------------------------
    // Typed Model Mappers (GlobalConfig, DeviceStatus, DeviceCommand, BlockedLog)
    // -------------------------------------------------------------------------

    public static Dictionary<string, object?> ToFields(GlobalConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.EnsureNonNullCollections();

        var fields = new Dictionary<string, object?>
        {
            ["maxContinuousMinutes"] = config.MaxContinuousMinutes,
            ["resetBreakMinutes"] = config.ResetBreakMinutes,
            ["parentPinHash"] = config.ParentPinHash,
            ["requireOneTimeCodeOnPc"] = config.RequireOneTimeCodeOnPc,
            ["enforceSafeSearch"] = config.EnforceSafeSearch,
            ["enforceYoutubeRestrictedMode"] = config.EnforceYoutubeRestrictedMode,
            ["blockIncognito"] = config.BlockIncognito,
            ["blockVpn"] = config.BlockVpn,
            ["blockVpnAndProxy"] = config.BlockVpnAndProxy,
            ["blockExtraBrowsers"] = config.BlockExtraBrowsers,
            ["blockUntrustedDownloadsExe"] = config.BlockUntrustedDownloadsExe,
            ["autoUpdatePc"] = config.AutoUpdatePc,
            ["eyeCareEnabled"] = config.EyeCareEnabled,
            ["dailyQuotaEnabled"] = config.DailyQuotaEnabled,
            ["weekdayDailyLimitMinutes"] = config.WeekdayDailyLimitMinutes,
            ["weekendDailyLimitMinutes"] = config.WeekendDailyLimitMinutes,
            ["weekdayDailyQuotaMinutes"] = config.WeekdayDailyQuotaMinutes,
            ["weekendDailyQuotaMinutes"] = config.WeekendDailyQuotaMinutes,
            ["monitoredGames"] = config.MonitoredGames,
            ["monitoredWebKeywords"] = config.MonitoredWebKeywords,
            ["customBlockedDomains"] = config.CustomBlockedDomains,
            ["blockedDomainKeywords"] = config.BlockedDomainKeywords,
            ["blockedTitleKeywords"] = config.BlockedTitleKeywords,
            ["whitelistDomainKeywords"] = config.WhitelistDomainKeywords,
            ["whitelistTitleKeywords"] = config.WhitelistTitleKeywords,
            ["educationalYoutubeKeywords"] = config.EducationalYoutubeKeywords,
            ["parentFcmTokens"] = config.ParentFcmTokens,
            ["alwaysAllowedApps"] = config.AlwaysAllowedApps,
            ["blockedServices"] = config.BlockedServices,
            ["examAllowedDomains"] = config.ExamAllowedDomains,
            ["blocklistSources"] = config.BlocklistSources,
            ["configRevision"] = config.ConfigRevision,
            ["globalCurfewEnabled"] = config.GlobalCurfewEnabled,
            ["globalFocusSchedules"] = config.GlobalFocusSchedules
        };

        if (!string.IsNullOrWhiteSpace(config.YoutubeMode)) fields["youtubeMode"] = config.YoutubeMode;
        if (!string.IsNullOrWhiteSpace(config.GameMode)) fields["gameMode"] = config.GameMode;
        if (!string.IsNullOrWhiteSpace(config.AiMode)) fields["aiMode"] = config.AiMode;
        if (!string.IsNullOrWhiteSpace(config.ProtectionPreset)) fields["protectionPreset"] = config.ProtectionPreset;
        if (!string.IsNullOrWhiteSpace(config.GlobalCurfewStart)) fields["globalCurfewStart"] = config.GlobalCurfewStart;
        if (!string.IsNullOrWhiteSpace(config.GlobalCurfewEnd)) fields["globalCurfewEnd"] = config.GlobalCurfewEnd;
        if (!string.IsNullOrWhiteSpace(config.GlobalWeekendCurfewStart)) fields["globalWeekendCurfewStart"] = config.GlobalWeekendCurfewStart;
        if (!string.IsNullOrWhiteSpace(config.GlobalWeekendCurfewEnd)) fields["globalWeekendCurfewEnd"] = config.GlobalWeekendCurfewEnd;
        if (!string.IsNullOrWhiteSpace(config.GlobalCurfewAction)) fields["globalCurfewAction"] = config.GlobalCurfewAction;

        if (!string.IsNullOrWhiteSpace(config.ParentTotpSecret))
        {
            fields["parentTotpSecret"] = config.ParentTotpSecret;
        }

        return fields;
    }

    public static GlobalConfig MapToGlobalConfig(
        IDictionary<string, object?> raw,
        out Dictionary<string, object?>? missingFields)
    {
        GlobalConfig defaults = GlobalConfig.CreateDefault();
        missingFields = null;

        var config = new GlobalConfig
        {
            MaxContinuousMinutes = ReadInt(raw, "maxContinuousMinutes", defaults.MaxContinuousMinutes),
            ResetBreakMinutes = ReadInt(raw, "resetBreakMinutes", defaults.ResetBreakMinutes),
            ParentPinHash = ReadString(raw, "parentPinHash", defaults.ParentPinHash),
            ParentTotpSecret = ReadNullableString(raw, "parentTotpSecret"),
            RequireOneTimeCodeOnPc = ReadBool(raw, "requireOneTimeCodeOnPc", false),
            EnforceSafeSearch = ReadBool(raw, "enforceSafeSearch", true),
            EnforceYoutubeRestrictedMode = ReadBool(raw, "enforceYoutubeRestrictedMode", true),
            BlockIncognito = ReadBool(raw, "blockIncognito", true),
            BlockVpn = ReadBool(raw, "blockVpn", true),
            BlockVpnAndProxy = ReadBool(raw, "blockVpnAndProxy", ReadBool(raw, "blockVpn", true)),
            BlockExtraBrowsers = ReadBool(raw, "blockExtraBrowsers", true),
            BlockUntrustedDownloadsExe = ReadBool(raw, "blockUntrustedDownloadsExe", true),
            AutoUpdatePc = ReadBool(raw, "autoUpdatePc", true),
            EyeCareEnabled = ReadBool(raw, "eyeCareEnabled", true),
            DailyQuotaEnabled = ReadBool(raw, "dailyQuotaEnabled", true),
            WeekdayDailyLimitMinutes = ReadInt(raw, "weekdayDailyLimitMinutes", 60),
            WeekendDailyLimitMinutes = ReadInt(raw, "weekendDailyLimitMinutes", 120),
            WeekdayDailyQuotaMinutes = ReadInt(raw, "weekdayDailyQuotaMinutes", 0),
            WeekendDailyQuotaMinutes = ReadInt(raw, "weekendDailyQuotaMinutes", 0),
            MonitoredGames = ReadStringList(raw, "monitoredGames") ?? [],
            MonitoredWebKeywords = ReadStringList(raw, "monitoredWebKeywords") ?? [],
            CustomBlockedDomains = ReadStringList(raw, "customBlockedDomains") ?? [],
            BlockedDomainKeywords = ReadStringList(raw, "blockedDomainKeywords") ?? [.. GlobalConfig.DefaultBlockedDomainKeywords],
            BlockedTitleKeywords = ReadStringList(raw, "blockedTitleKeywords") ?? [.. GlobalConfig.DefaultBlockedTitleKeywords],
            WhitelistDomainKeywords = ReadStringList(raw, "whitelistDomainKeywords") ?? [.. GlobalConfig.DefaultWhitelistDomainKeywords],
            WhitelistTitleKeywords = ReadStringList(raw, "whitelistTitleKeywords") ?? [.. GlobalConfig.DefaultWhitelistTitleKeywords],
            EducationalYoutubeKeywords = ReadStringList(raw, "educationalYoutubeKeywords") ?? [.. GlobalConfig.DefaultEducationalYoutubeKeywords],
            ParentFcmTokens = ReadStringList(raw, "parentFcmTokens") ?? [],
            AlwaysAllowedApps = ReadStringList(raw, "alwaysAllowedApps") ?? [.. GlobalConfig.DefaultAlwaysAllowedApps],
            BlockedServices = ReadStringList(raw, "blockedServices") ?? [],
            ExamAllowedDomains = ReadStringList(raw, "examAllowedDomains") ?? [.. GlobalConfig.DefaultExamAllowedDomains],
            BlocklistSources = ReadBlocklistSources(raw, "blocklistSources") ?? [.. defaults.BlocklistSources],
            ConfigRevision = ReadLong(raw, "configRevision", 0),
            YoutubeMode = ReadNullableString(raw, "youtubeMode"),
            GameMode = ReadNullableString(raw, "gameMode"),
            AiMode = ReadNullableString(raw, "aiMode"),
            ProtectionPreset = ReadNullableString(raw, "protectionPreset"),
            GlobalCurfewEnabled = ReadBool(raw, "globalCurfewEnabled", false),
            GlobalCurfewStart = ReadNullableString(raw, "globalCurfewStart"),
            GlobalCurfewEnd = ReadNullableString(raw, "globalCurfewEnd"),
            GlobalWeekendCurfewStart = ReadNullableString(raw, "globalWeekendCurfewStart"),
            GlobalWeekendCurfewEnd = ReadNullableString(raw, "globalWeekendCurfewEnd"),
            GlobalCurfewAction = ReadNullableString(raw, "globalCurfewAction"),
            GlobalFocusSchedules = ReadFocusSchedules(raw, "globalFocusSchedules")
        };

        // Backfill missing fields identically to Admin SDK DeserializeAndBackfillConfig
        if (!HasNonNull(raw, "blockedDomainKeywords"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["blockedDomainKeywords"] = config.BlockedDomainKeywords;
        }

        if (!HasNonNull(raw, "blockedTitleKeywords"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["blockedTitleKeywords"] = config.BlockedTitleKeywords;
        }

        if (!HasNonNull(raw, "whitelistDomainKeywords"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["whitelistDomainKeywords"] = config.WhitelistDomainKeywords;
        }

        if (!HasNonNull(raw, "whitelistTitleKeywords"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["whitelistTitleKeywords"] = config.WhitelistTitleKeywords;
        }

        if (!HasNonNull(raw, "educationalYoutubeKeywords"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["educationalYoutubeKeywords"] = config.EducationalYoutubeKeywords;
        }

        if (!HasNonNull(raw, "blocklistSources"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["blocklistSources"] = config.BlocklistSources;
        }

        if (!HasNonNull(raw, "enforceSafeSearch"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["enforceSafeSearch"] = true;
        }

        if (!HasNonNull(raw, "enforceYoutubeRestrictedMode"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["enforceYoutubeRestrictedMode"] = true;
        }

        if (!HasNonNull(raw, "blockIncognito"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["blockIncognito"] = true;
        }

        if (!HasNonNull(raw, "blockVpn"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["blockVpn"] = true;
        }

        if (!HasNonNull(raw, "blockVpnAndProxy"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["blockVpnAndProxy"] = config.BlockVpnAndProxy;
        }

        if (!HasNonNull(raw, "blockExtraBrowsers"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["blockExtraBrowsers"] = true;
        }

        if (!HasNonNull(raw, "blockUntrustedDownloadsExe"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["blockUntrustedDownloadsExe"] = true;
        }

        if (!HasNonNull(raw, "autoUpdatePc"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["autoUpdatePc"] = true;
        }

        if (!HasNonNull(raw, "eyeCareEnabled"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["eyeCareEnabled"] = true;
        }

        if (!HasNonNull(raw, "dailyQuotaEnabled"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["dailyQuotaEnabled"] = true;
        }

        if (!HasNonNull(raw, "weekdayDailyLimitMinutes"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["weekdayDailyLimitMinutes"] = 60;
        }

        if (!HasNonNull(raw, "weekendDailyLimitMinutes"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["weekendDailyLimitMinutes"] = 120;
        }

        if (!HasNonNull(raw, "weekdayDailyQuotaMinutes"))
        {
            int effectiveWeekday = config.WeekdayDailyLimitMinutes > 0 ? config.WeekdayDailyLimitMinutes : 60;
            config.WeekdayDailyQuotaMinutes = effectiveWeekday;
            missingFields ??= new Dictionary<string, object?>();
            missingFields["weekdayDailyQuotaMinutes"] = effectiveWeekday;
        }

        if (!HasNonNull(raw, "weekendDailyQuotaMinutes"))
        {
            int effectiveWeekend = config.WeekendDailyLimitMinutes > 0 ? config.WeekendDailyLimitMinutes : 120;
            config.WeekendDailyQuotaMinutes = effectiveWeekend;
            missingFields ??= new Dictionary<string, object?>();
            missingFields["weekendDailyQuotaMinutes"] = effectiveWeekend;
        }

        if (!HasNonNull(raw, "requireOneTimeCodeOnPc"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["requireOneTimeCodeOnPc"] = false;
        }

        if (!HasNonNull(raw, "alwaysAllowedApps"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["alwaysAllowedApps"] = config.AlwaysAllowedApps;
        }

        if (!HasNonNull(raw, "blockedServices"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["blockedServices"] = config.BlockedServices;
        }

        if (!HasNonNull(raw, "examAllowedDomains"))
        {
            missingFields ??= new Dictionary<string, object?>();
            missingFields["examAllowedDomains"] = config.ExamAllowedDomains;
        }

        config.EnsureNonNullCollections();
        return config;
    }

    public static Dictionary<string, object?> ToFullDeviceFields(DeviceStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);

        string safeDeviceName = string.IsNullOrWhiteSpace(status.DeviceName) ? Environment.MachineName : status.DeviceName.Trim();
        if (string.IsNullOrWhiteSpace(safeDeviceName))
        {
            safeDeviceName = "KidGuard-PC";
        }

        var fields = new Dictionary<string, object?>
        {
            ["deviceId"] = TruncateString(status.DeviceId ?? string.Empty, 128),
            ["deviceName"] = TruncateString(safeDeviceName, 100),
            ["isOnline"] = status.IsOnline,
            ["lastHeartbeat"] = status.LastHeartbeat == default ? Timestamp.GetCurrentTimestamp() : status.LastHeartbeat,
            ["currentApp"] = TruncateString(status.CurrentApp ?? string.Empty, 300),
            ["currentWindowTitle"] = TruncateString(status.CurrentWindowTitle ?? string.Empty, 1000),
            ["activeSeconds"] = status.ActiveSeconds,
            ["breakSeconds"] = status.BreakSeconds,
            ["bonusSeconds"] = status.BonusSeconds,
            ["isAlertShowing"] = status.IsAlertShowing,
            ["extraTimeRequestedAt"] = status.ExtraTimeRequestedAt,
            ["dailyDate"] = status.DailyDate ?? string.Empty,
            ["dailyTotalActiveSeconds"] = status.DailyTotalActiveSeconds,
            ["dailyAppUsage"] = status.DailyAppUsage ?? new Dictionary<string, int>(),
            ["weeklyUsage"] = status.WeeklyUsage ?? new Dictionary<string, int>(),
            ["dailyQuotaEnabled"] = status.DailyQuotaEnabled,
            ["weekdayDailyLimitMinutes"] = status.WeekdayDailyLimitMinutes,
            ["weekendDailyLimitMinutes"] = status.WeekendDailyLimitMinutes,
            ["customMaxContinuousMinutes"] = status.CustomMaxContinuousMinutes,
            ["customResetBreakMinutes"] = status.CustomResetBreakMinutes,
            ["curfewEnabled"] = status.CurfewEnabled,
            ["curfewStart"] = status.CurfewStart ?? string.Empty,
            ["curfewEnd"] = status.CurfewEnd ?? string.Empty,
            ["weekendCurfewStart"] = status.WeekendCurfewStart,
            ["weekendCurfewEnd"] = status.WeekendCurfewEnd,
            ["curfewAction"] = string.IsNullOrWhiteSpace(status.CurfewAction) ? "LOCK_SCREEN" : status.CurfewAction,
            ["isLockedByParent"] = status.IsLockedByParent,
            ["focusModeUntil"] = status.FocusModeUntil,
            ["focusSchedules"] = status.FocusSchedules ?? [],
            ["allowEducationalYoutubeInFocus"] = status.AllowEducationalYoutubeInFocus,
            ["latestWeeklyDigest"] = status.LatestWeeklyDigest,
            ["parentModeUntil"] = status.ParentModeUntil,
            ["rewardBankMinutes"] = status.RewardBankMinutes,
            ["customWeekdayQuotaMinutes"] = status.CustomWeekdayQuotaMinutes,
            ["customWeekendQuotaMinutes"] = status.CustomWeekendQuotaMinutes,
            ["lastActionSummary"] = status.LastActionSummary ?? string.Empty,
            ["weeklyHistory"] = status.WeeklyHistory ?? new Dictionary<string, DailyHistoryEntry>(),
            ["perAppLimits"] = status.PerAppLimits ?? new Dictionary<string, int>(),
            ["todayOverride"] = status.TodayOverride,
            ["pauseInternet"] = status.PauseInternet,
            ["pauseInternetUntilUtc"] = status.PauseInternetUntilUtc,
            ["examAllowlistMode"] = status.ExamAllowlistMode,
            ["examModeUntilUtc"] = status.ExamModeUntilUtc,
            ["pendingApprovalRequests"] = status.PendingApprovalRequests ?? []
        };

        return fields;
    }

    public static Dictionary<string, object?> ToTelemetryFields(DeviceStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);

        var fields = new Dictionary<string, object?>
        {
            ["deviceId"] = TruncateString(status.DeviceId ?? string.Empty, 128),
            ["isOnline"] = status.IsOnline,
            ["lastHeartbeat"] = status.LastHeartbeat == default ? Timestamp.GetCurrentTimestamp() : status.LastHeartbeat,
            ["currentApp"] = TruncateString(status.CurrentApp ?? string.Empty, 300),
            ["currentWindowTitle"] = TruncateString(status.CurrentWindowTitle ?? string.Empty, 1000),
            ["activeSeconds"] = status.ActiveSeconds,
            ["breakSeconds"] = status.BreakSeconds,
            ["bonusSeconds"] = status.BonusSeconds,
            ["isAlertShowing"] = status.IsAlertShowing
        };

        if (!string.IsNullOrWhiteSpace(status.DailyDate))
        {
            fields["dailyDate"] = status.DailyDate;
        }

        if (status.DailyTotalActiveSeconds >= 0)
        {
            fields["dailyTotalActiveSeconds"] = status.DailyTotalActiveSeconds;
        }

        if (status.DailyAppUsage is not null)
        {
            fields["dailyAppUsage"] = status.DailyAppUsage;
        }

        if (status.WeeklyUsage is not null)
        {
            fields["weeklyUsage"] = status.WeeklyUsage;
        }

        if (status.WeeklyHistory is not null)
        {
            fields["weeklyHistory"] = status.WeeklyHistory;
        }

        return fields;
    }

    public static DeviceStatus MapToDeviceStatus(string docId, IDictionary<string, object?> raw)
    {
        string resolvedId = ReadString(raw, "deviceId", docId);
        if (string.IsNullOrWhiteSpace(resolvedId))
        {
            resolvedId = docId;
        }

        string curfewAction = ReadString(raw, "curfewAction", "LOCK_SCREEN");
        if (string.IsNullOrWhiteSpace(curfewAction))
        {
            curfewAction = "LOCK_SCREEN";
        }

        return new DeviceStatus
        {
            DeviceId = resolvedId,
            DeviceName = ReadString(raw, "deviceName", string.Empty),
            IsOnline = ReadBool(raw, "isOnline", false),
            LastHeartbeat = ReadTimestamp(raw, "lastHeartbeat") ?? default,
            CurrentApp = ReadString(raw, "currentApp", string.Empty),
            CurrentWindowTitle = ReadString(raw, "currentWindowTitle", string.Empty),
            ActiveSeconds = ReadInt(raw, "activeSeconds", 0),
            BreakSeconds = ReadInt(raw, "breakSeconds", 0),
            BonusSeconds = ReadInt(raw, "bonusSeconds", 0),
            IsAlertShowing = ReadBool(raw, "isAlertShowing", false),
            ExtraTimeRequestedAt = ReadTimestamp(raw, "extraTimeRequestedAt"),
            DailyDate = ReadString(raw, "dailyDate", string.Empty),
            DailyTotalActiveSeconds = ReadInt(raw, "dailyTotalActiveSeconds", 0),
            DailyAppUsage = ReadIntMap(raw, "dailyAppUsage"),
            WeeklyUsage = ReadIntMap(raw, "weeklyUsage"),
            WeeklyHistory = ReadWeeklyHistory(raw, "weeklyHistory"),
            DailyQuotaEnabled = ReadNullableBool(raw, "dailyQuotaEnabled"),
            WeekdayDailyLimitMinutes = ReadNullableInt(raw, "weekdayDailyLimitMinutes"),
            WeekendDailyLimitMinutes = ReadNullableInt(raw, "weekendDailyLimitMinutes"),
            CustomMaxContinuousMinutes = ReadNullableInt(raw, "customMaxContinuousMinutes"),
            CustomResetBreakMinutes = ReadNullableInt(raw, "customResetBreakMinutes"),
            CustomWeekdayQuotaMinutes = ReadNullableInt(raw, "customWeekdayQuotaMinutes"),
            CustomWeekendQuotaMinutes = ReadNullableInt(raw, "customWeekendQuotaMinutes"),
            CurfewEnabled = ReadBool(raw, "curfewEnabled", false),
            CurfewStart = ReadString(raw, "curfewStart", string.Empty),
            CurfewEnd = ReadString(raw, "curfewEnd", string.Empty),
            WeekendCurfewStart = ReadNullableString(raw, "weekendCurfewStart"),
            WeekendCurfewEnd = ReadNullableString(raw, "weekendCurfewEnd"),
            CurfewAction = curfewAction,
            IsLockedByParent = ReadBool(raw, "isLockedByParent", false),
            FocusModeUntil = ReadTimestamp(raw, "focusModeUntil"),
            FocusSchedules = ReadFocusSchedules(raw, "focusSchedules"),
            AllowEducationalYoutubeInFocus = ReadBool(raw, "allowEducationalYoutubeInFocus", false),
            LatestWeeklyDigest = ReadWeeklyDigest(raw, "latestWeeklyDigest"),
            ParentModeUntil = ReadTimestamp(raw, "parentModeUntil"),
            RewardBankMinutes = ReadInt(raw, "rewardBankMinutes", 0),
            LastActionSummary = ReadString(raw, "lastActionSummary", string.Empty),
            PerAppLimits = ReadIntMap(raw, "perAppLimits"),
            TodayOverride = ReadTodayOverride(raw, "todayOverride"),
            PauseInternet = ReadBool(raw, "pauseInternet", false),
            PauseInternetUntilUtc = ReadTimestamp(raw, "pauseInternetUntilUtc"),
            ExamAllowlistMode = ReadBool(raw, "examAllowlistMode", false),
            ExamModeUntilUtc = ReadTimestamp(raw, "examModeUntilUtc"),
            PendingApprovalRequests = ReadApprovalRequests(raw, "pendingApprovalRequests"),
            PcVersion = ReadNullableString(raw, "pcVersion"),
            AppliedConfigRevision = ReadNullableLong(raw, "appliedConfigRevision"),
            AppliedConfigAt = ReadTimestamp(raw, "appliedConfigAt"),
            AppliedConfigError = ReadNullableString(raw, "appliedConfigError"),
            DeviceTimezone = ReadNullableString(raw, "deviceTimezone"),
            DailyStatsSchemaVersion = ReadNullableInt(raw, "dailyStatsSchemaVersion"),
            InheritGlobalSchedule = ReadNullableBool(raw, "inheritGlobalSchedule")
        };
    }

    public static DeviceCommand MapToDeviceCommand(string docId, IDictionary<string, object?> raw)
    {
        return new DeviceCommand
        {
            Id = docId,
            Type = ReadString(raw, "type", string.Empty),
            Status = ReadString(raw, "status", string.Empty),
            CreatedAt = ReadTimestamp(raw, "createdAt"),
            Minutes = ReadNullableInt(raw, "minutes"),
            Message = ReadNullableString(raw, "message"),
            RequireClose = ReadNullableBool(raw, "requireClose"),
            DelaySeconds = ReadNullableInt(raw, "delaySeconds"),
            ActedBy = ReadNullableString(raw, "actedBy"),
            UseRewardBank = ReadNullableBool(raw, "useRewardBank"),
            RequestId = ReadNullableString(raw, "requestId"),
            Decision = ReadNullableString(raw, "decision"),
            FileSha256 = ReadNullableString(raw, "fileSha256"),
            Target = ReadNullableString(raw, "target"),
            CommandId = ReadNullableString(raw, "commandId"),
            ExpiresAt = ReadTimestamp(raw, "expiresAt"),
            GrantTarget = ReadNullableString(raw, "grantTarget"),
            Result = ReadNullableString(raw, "result"),
            ExecutedAt = ReadTimestamp(raw, "executedAt")
        };
    }

    public static Dictionary<string, object?> ToFields(DeviceCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var fields = new Dictionary<string, object?>
        {
            ["type"] = command.Type ?? string.Empty,
            ["status"] = command.Status ?? string.Empty
        };

        if (command.CreatedAt.HasValue)
        {
            fields["createdAt"] = command.CreatedAt.Value;
        }
        if (command.Minutes.HasValue)
        {
            fields["minutes"] = command.Minutes.Value;
        }
        if (command.Message is not null)
        {
            fields["message"] = command.Message;
        }
        if (command.RequireClose.HasValue)
        {
            fields["requireClose"] = command.RequireClose.Value;
        }
        if (command.DelaySeconds.HasValue)
        {
            fields["delaySeconds"] = command.DelaySeconds.Value;
        }
        if (command.ActedBy is not null)
        {
            fields["actedBy"] = command.ActedBy;
        }
        if (command.UseRewardBank.HasValue)
        {
            fields["useRewardBank"] = command.UseRewardBank.Value;
        }
        if (command.RequestId is not null)
        {
            fields["requestId"] = command.RequestId;
        }
        if (command.Decision is not null)
        {
            fields["decision"] = command.Decision;
        }
        if (command.FileSha256 is not null)
        {
            fields["fileSha256"] = command.FileSha256;
        }
        if (command.Target is not null)
        {
            fields["target"] = command.Target;
        }
        if (command.CommandId is not null)
        {
            fields["commandId"] = command.CommandId;
        }
        if (command.ExpiresAt.HasValue)
        {
            fields["expiresAt"] = command.ExpiresAt.Value;
        }
        if (command.GrantTarget is not null)
        {
            fields["grantTarget"] = command.GrantTarget;
        }
        if (command.Result is not null)
        {
            fields["result"] = command.Result;
        }
        if (command.ExecutedAt.HasValue)
        {
            fields["executedAt"] = command.ExecutedAt.Value;
        }

        return fields;
    }

    /// <summary>
    /// Upserts a durable per-day stat record at <c>devices/{deviceId}/dailyStats/{date}</c>.
    /// </summary>
    public Task<bool> UpsertDailyStatAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        string deviceId,
        DurableDailyStatRecord record,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);
        ArgumentNullException.ThrowIfNull(record);

        string docPath = pathProvider.GetDeviceDailyStatDocumentPath(deviceId, record.Date);
        var fields = ToDailyStatFields(record);
        return PatchDocumentAsync(
            projectId,
            idToken,
            docPath,
            fields,
            requireExisting: false,
            updateMaskFieldPaths: fields.Keys.ToArray(),
            deleteFieldPaths: null,
            cancellationToken);
    }

    /// <summary>
    /// Lists durable per-day stats from <c>devices/{deviceId}/dailyStats</c>, optionally filtered by inclusive
    /// <paramref name="fromDate"/> and <paramref name="toDate"/> (<c>yyyy-MM-dd</c>).
    /// </summary>
    public async Task<List<DurableDailyStatRecord>> GetDailyStatsRangeAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        string deviceId,
        string? fromDate = null,
        string? toDate = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return [];
        }

        var results = new List<DurableDailyStatRecord>();
        string baseUrl = BuildDocumentUrl(projectId, pathProvider.GetDeviceDailyStatsCollectionPath(deviceId));
        string? pageToken = null;
        int safetyPages = 0;

        do
        {
            safetyPages++;
            string url = string.IsNullOrEmpty(pageToken)
                ? $"{baseUrl}?pageSize=100"
                : $"{baseUrl}?pageSize=100&pageToken={Uri.EscapeDataString(pageToken)}";

            using HttpResponseMessage response = await SendAuthenticatedJsonAsync(
                HttpMethod.Get,
                url,
                idToken,
                jsonPayload: null,
                cancellationToken).ConfigureAwait(false);

            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                break;
            }

            EnsureSuccess(response.StatusCode, body);

            using JsonDocument doc = JsonDocument.Parse(body);
            JsonElement root = doc.RootElement;
            if (root.TryGetProperty("documents", out JsonElement docsEl) && docsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in docsEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    string docId = ExtractDocumentId(item.TryGetProperty("name", out JsonElement nameEl) ? nameEl.GetString() : null);
                    Dictionary<string, object?> raw = ExtractDocumentFields(item);
                    DurableDailyStatRecord rec = MapToDurableDailyStat(deviceId, pathProvider.CloudFamilyUid, docId, raw);
                    if (!DurableDailyHistoryStore.IsValidDateKey(rec.Date))
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(fromDate) && string.CompareOrdinal(rec.Date, fromDate) < 0)
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(toDate) && string.CompareOrdinal(rec.Date, toDate) > 0)
                    {
                        continue;
                    }

                    results.Add(rec);
                }
            }

            pageToken = root.TryGetProperty("nextPageToken", out JsonElement nextEl) && nextEl.ValueKind == JsonValueKind.String
                ? nextEl.GetString()
                : null;
        }
        while (!string.IsNullOrWhiteSpace(pageToken) && safetyPages < 12);

        results.Sort((a, b) => string.CompareOrdinal(a.Date, b.Date));
        return results;
    }

    public Task<bool> UpdateCommandStatusAsync(
        string projectId,
        string idToken,
        FirestorePathProvider pathProvider,
        string deviceId,
        string commandId,
        string status,
        string? result = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);
        string docPath = pathProvider.GetDeviceCommandDocumentPath(deviceId, commandId);
        var fields = new Dictionary<string, object?>
        {
            ["status"] = status,
            ["executedAt"] = Timestamp.GetCurrentTimestamp()
        };
        if (!string.IsNullOrWhiteSpace(result))
        {
            fields["result"] = TruncateString(result.Trim(), 300);
        }

        return PatchDocumentAsync(
            projectId,
            idToken,
            docPath,
            fields,
            requireExisting: false,
            updateMaskFieldPaths: fields.Keys.ToArray(),
            deleteFieldPaths: null,
            cancellationToken);
    }

    public static Dictionary<string, object?> ToDailyStatFields(DurableDailyStatRecord record)
    {
        var fields = new Dictionary<string, object?>
        {
            ["schemaVersion"] = record.SchemaVersion,
            ["deviceId"] = TruncateString(record.DeviceId ?? string.Empty, 128),
            ["date"] = record.Date,
            ["timeZoneId"] = TruncateString(record.TimeZoneId ?? TimeZoneInfo.Local.Id, 100),
            ["revision"] = record.Revision,
            ["authoritativeSource"] = TruncateString(record.AuthoritativeSource ?? "pc", 40),
            ["activeSeconds"] = Math.Max(0, record.ActiveSeconds),
            ["entertainmentSeconds"] = Math.Max(0, record.EntertainmentSeconds),
            ["bonusSeconds"] = Math.Max(0, record.BonusSeconds),
            ["blockedCount"] = Math.Max(0, record.BlockedCount),
            ["securityAlertCount"] = Math.Max(0, record.SecurityAlertCount),
            ["rewardMinutes"] = Math.Max(0, record.RewardMinutes),
            ["appUsage"] = record.AppUsage ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
            ["updatedAtUtc"] = Timestamp.FromDateTime(
                record.UpdatedAtUtc.Kind == DateTimeKind.Utc
                    ? record.UpdatedAtUtc
                    : record.UpdatedAtUtc.ToUniversalTime())
        };

        if (!string.IsNullOrWhiteSpace(record.FamilyUid))
        {
            fields["familyUid"] = record.FamilyUid;
        }

        if (record.DeletedAtUtc.HasValue)
        {
            DateTime delUtc = record.DeletedAtUtc.Value.Kind == DateTimeKind.Utc
                ? record.DeletedAtUtc.Value
                : record.DeletedAtUtc.Value.ToUniversalTime();
            fields["deletedAtUtc"] = Timestamp.FromDateTime(delUtc);
            if (!string.IsNullOrWhiteSpace(record.DeletedBy))
            {
                fields["deletedBy"] = TruncateString(record.DeletedBy, 80);
            }
        }

        return fields;
    }

    public static DurableDailyStatRecord MapToDurableDailyStat(
        string deviceId,
        string? familyUid,
        string docId,
        IDictionary<string, object?> raw)
    {
        string dateKey = ReadString(raw, "date", docId);
        if (!DurableDailyHistoryStore.IsValidDateKey(dateKey))
        {
            dateKey = docId;
        }

        return new DurableDailyStatRecord
        {
            SchemaVersion = ReadInt(raw, "schemaVersion", DurableDailyStatRecord.CurrentSchemaVersion),
            DeviceId = ReadString(raw, "deviceId", deviceId),
            FamilyUid = ReadNullableString(raw, "familyUid") ?? familyUid,
            Date = dateKey,
            TimeZoneId = ReadString(raw, "timeZoneId", TimeZoneInfo.Local.Id),
            Revision = ReadLong(raw, "revision", 1),
            SyncedRevision = ReadLong(raw, "revision", 1),
            AuthoritativeSource = ReadString(raw, "authoritativeSource", "cloud"),
            ActiveSeconds = Math.Max(0, ReadInt(raw, "activeSeconds", 0)),
            EntertainmentSeconds = Math.Max(0, ReadInt(raw, "entertainmentSeconds", ReadInt(raw, "activeSeconds", 0))),
            BonusSeconds = Math.Max(0, ReadInt(raw, "bonusSeconds", 0)),
            BlockedCount = Math.Max(0, ReadInt(raw, "blockedCount", 0)),
            SecurityAlertCount = Math.Max(0, ReadInt(raw, "securityAlertCount", 0)),
            RewardMinutes = Math.Max(0, ReadInt(raw, "rewardMinutes", 0)),
            AppUsage = ReadIntMap(raw, "appUsage"),
            UpdatedAtUtc = ReadTimestamp(raw, "updatedAtUtc")?.ToDateTime() ?? DateTime.UtcNow,
            DeletedAtUtc = ReadTimestamp(raw, "deletedAtUtc")?.ToDateTime(),
            DeletedBy = ReadNullableString(raw, "deletedBy")
        };
    }

    public static Dictionary<string, object?> ToFields(BlockedLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        string safeDeviceId = string.IsNullOrWhiteSpace(log.DeviceId) ? "unknown" : log.DeviceId.Trim();
        string safeDomain = string.IsNullOrWhiteSpace(log.Domain) ? "unknown" : log.Domain.Trim();
        string safeCategory = string.IsNullOrWhiteSpace(log.Category) ? "blocked" : log.Category.Trim();

        return new Dictionary<string, object?>
        {
            ["deviceId"] = TruncateString(safeDeviceId, 300),
            ["deviceName"] = TruncateString(log.DeviceName?.Trim() ?? string.Empty, 300),
            ["domain"] = TruncateString(safeDomain, 300),
            ["category"] = TruncateString(safeCategory, 300),
            ["timestamp"] = log.Timestamp == default ? Timestamp.GetCurrentTimestamp() : log.Timestamp
        };
    }

    public static BlockedLog MapToBlockedLog(IDictionary<string, object?> raw)
    {
        return new BlockedLog
        {
            DeviceId = ReadString(raw, "deviceId", string.Empty),
            DeviceName = ReadString(raw, "deviceName", string.Empty),
            Domain = ReadString(raw, "domain", string.Empty),
            Category = ReadString(raw, "category", string.Empty),
            Timestamp = ReadTimestamp(raw, "timestamp") ?? default
        };
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }

    // -------------------------------------------------------------------------
    // HTTP Helpers
    // -------------------------------------------------------------------------

    private async Task<JsonDocument?> GetDocumentRawAsync(
        string projectId,
        string idToken,
        string relativeDocumentPath,
        CancellationToken cancellationToken)
    {
        string url = BuildDocumentUrl(projectId, relativeDocumentPath);
        using HttpResponseMessage response = await SendAuthenticatedJsonAsync(
            HttpMethod.Get,
            url,
            idToken,
            jsonPayload: null,
            cancellationToken).ConfigureAwait(false);

        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        EnsureSuccess(response.StatusCode, body);
        return JsonDocument.Parse(body);
    }

    private async Task<bool> PatchDocumentAsync(
        string projectId,
        string idToken,
        string relativeDocumentPath,
        IDictionary<string, object?> fields,
        bool requireExisting,
        IReadOnlyCollection<string>? updateMaskFieldPaths,
        IReadOnlyCollection<string>? deleteFieldPaths,
        CancellationToken cancellationToken)
    {
        string baseUrl = BuildDocumentUrl(projectId, relativeDocumentPath);
        var queryParts = new List<string>();

        if (updateMaskFieldPaths is { Count: > 0 })
        {
            foreach (string fieldPath in updateMaskFieldPaths.Distinct(StringComparer.Ordinal))
            {
                if (!string.IsNullOrWhiteSpace(fieldPath))
                {
                    queryParts.Add($"updateMask.fieldPaths={Uri.EscapeDataString(fieldPath)}");
                }
            }
        }

        if (requireExisting)
        {
            queryParts.Add("currentDocument.exists=true");
        }

        string url = queryParts.Count > 0 ? $"{baseUrl}?{string.Join("&", queryParts)}" : baseUrl;

        var filteredFields = new Dictionary<string, object?>(StringComparer.Ordinal);
        HashSet<string>? deleted = deleteFieldPaths is { Count: > 0 }
            ? new HashSet<string>(deleteFieldPaths, StringComparer.Ordinal)
            : null;

        foreach ((string key, object? val) in fields)
        {
            if (deleted is not null && deleted.Contains(key))
            {
                continue;
            }

            filteredFields[key] = val;
        }

        var payload = new JsonObject
        {
            ["fields"] = ToFirestoreFields(filteredFields)
        };

        using HttpResponseMessage response = await SendAuthenticatedJsonAsync(
            HttpMethod.Patch,
            url,
            idToken,
            payload.ToJsonString(),
            cancellationToken).ConfigureAwait(false);

        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (requireExisting && IsDocumentNotFoundFailure(response.StatusCode, body))
        {
            return false;
        }

        EnsureSuccess(response.StatusCode, body);
        return true;
    }

    private async Task<HttpResponseMessage> SendAuthenticatedJsonAsync(
        HttpMethod method,
        string url,
        string idToken,
        string? jsonPayload,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idToken))
        {
            throw new InvalidOperationException("Firebase idToken không được để trống.");
        }

        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", idToken.Trim());
        if (jsonPayload is not null)
        {
            request.Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
        }

        return await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public static string BuildDocumentUrl(string projectId, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(projectId))
        {
            throw new ArgumentException("ProjectId không được để trống.", nameof(projectId));
        }

        string cleanRelative = (relativePath ?? string.Empty).Trim().Trim('/');
        string escapedSegments = string.Join(
            "/",
            cleanRelative
                .Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Select(Uri.EscapeDataString));

        return $"https://firestore.googleapis.com/v1/projects/{Uri.EscapeDataString(projectId.Trim())}/databases/(default)/documents/{escapedSegments}";
    }

    private static string ResolveRelaySendPushUrl(string pushRelayUrl)
    {
        string trimmed = pushRelayUrl.Trim().TrimEnd('/');
        return trimmed.EndsWith("/send-push", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : $"{trimmed}/send-push";
    }

    private static IReadOnlyCollection<string> BuildCombinedMask(
        IEnumerable<string> fieldKeys,
        IReadOnlyCollection<string>? deleteFieldPaths)
    {
        var list = new List<string>();
        foreach (string key in fieldKeys)
        {
            if (!string.IsNullOrWhiteSpace(key))
            {
                list.Add(key);
            }
        }

        if (deleteFieldPaths is not null)
        {
            foreach (string key in deleteFieldPaths)
            {
                if (!string.IsNullOrWhiteSpace(key) && !list.Contains(key, StringComparer.Ordinal))
                {
                    list.Add(key);
                }
            }
        }

        return list;
    }

    private static void EnsureSuccess(HttpStatusCode statusCode, string body)
    {
        if ((int)statusCode is >= 200 and < 300)
        {
            return;
        }

        (string? firestoreStatus, string? message) = TryParseFirestoreError(body);
        throw new FirestoreRestException(
            statusCode,
            firestoreStatus,
            message ?? $"Firestore REST HTTP {(int)statusCode}: {body}",
            body);
    }

    private static bool IsDocumentNotFoundFailure(HttpStatusCode statusCode, string body)
    {
        if (statusCode == HttpStatusCode.NotFound)
        {
            return true;
        }

        return statusCode == HttpStatusCode.BadRequest
            && body.Contains("No document to update", StringComparison.OrdinalIgnoreCase);
    }

    private static (string? Status, string? Message) TryParseFirestoreError(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return (null, null);
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            JsonElement root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
            {
                root = root[0];
            }

            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("error", out JsonElement errObj)
                && errObj.ValueKind == JsonValueKind.Object)
            {
                string? status = errObj.TryGetProperty("status", out JsonElement stEl) && stEl.ValueKind == JsonValueKind.String
                    ? stEl.GetString()
                    : null;
                string? msg = errObj.TryGetProperty("message", out JsonElement msgEl) && msgEl.ValueKind == JsonValueKind.String
                    ? msgEl.GetString()
                    : null;
                return (status, msg);
            }
        }
        catch (JsonException)
        {
            // Ignore non-JSON error payload
        }

        return (null, null);
    }

    private static Dictionary<string, object?> ExtractDocumentFields(JsonElement documentElement)
    {
        if (documentElement.ValueKind == JsonValueKind.Object
            && documentElement.TryGetProperty("fields", out JsonElement fieldsEl)
            && fieldsEl.ValueKind == JsonValueKind.Object)
        {
            return FromFirestoreFields(fieldsEl);
        }

        return new Dictionary<string, object?>(StringComparer.Ordinal);
    }

    private static string ExtractDocumentId(string? resourceName)
    {
        if (string.IsNullOrWhiteSpace(resourceName))
        {
            return string.Empty;
        }

        int idx = resourceName.LastIndexOf('/');
        return idx >= 0 && idx < resourceName.Length - 1
            ? resourceName[(idx + 1)..].Trim()
            : resourceName.Trim();
    }

    private static string FormatRfc3339Utc(DateTime value)
    {
        DateTime utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
        return utc.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);
    }

    private static string TruncateString(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..maxLength];
    }

    // -------------------------------------------------------------------------
    // Field Extraction Helpers
    // -------------------------------------------------------------------------

    private static bool HasNonNull(IDictionary<string, object?> raw, string key) =>
        raw.TryGetValue(key, out object? val) && val is not null;

    private static string ReadString(IDictionary<string, object?> raw, string key, string fallback)
    {
        if (raw.TryGetValue(key, out object? val) && val is string str)
        {
            return str;
        }

        return fallback;
    }

    private static string? ReadNullableString(IDictionary<string, object?> raw, string key)
    {
        return raw.TryGetValue(key, out object? val) && val is string str ? str : null;
    }

    private static int ReadInt(IDictionary<string, object?> raw, string key, int fallback)
    {
        if (!raw.TryGetValue(key, out object? val) || val is null)
        {
            return fallback;
        }

        return val switch
        {
            int i => i,
            long l => (int)Math.Clamp(l, int.MinValue, int.MaxValue),
            double d => (int)Math.Clamp(Math.Round(d), int.MinValue, int.MaxValue),
            _ => fallback
        };
    }

    private static long ReadLong(IDictionary<string, object?> raw, string key, long fallback)
    {
        if (!raw.TryGetValue(key, out object? val) || val is null)
        {
            return fallback;
        }

        return val switch
        {
            long l => l,
            int i => i,
            double d => (long)Math.Round(d),
            _ => fallback
        };
    }

    private static long? ReadNullableLong(IDictionary<string, object?> raw, string key)
    {
        if (!raw.TryGetValue(key, out object? val) || val is null)
        {
            return null;
        }

        return val switch
        {
            long l => l,
            int i => i,
            double d => (long)Math.Round(d),
            _ => null
        };
    }

    private static int? ReadNullableInt(IDictionary<string, object?> raw, string key)
    {
        if (!raw.TryGetValue(key, out object? val) || val is null)
        {
            return null;
        }

        return val switch
        {
            int i => i,
            long l => (int)Math.Clamp(l, int.MinValue, int.MaxValue),
            double d => (int)Math.Clamp(Math.Round(d), int.MinValue, int.MaxValue),
            _ => null
        };
    }

    private static bool ReadBool(IDictionary<string, object?> raw, string key, bool fallback)
    {
        return raw.TryGetValue(key, out object? val) && val is bool b ? b : fallback;
    }

    private static bool? ReadNullableBool(IDictionary<string, object?> raw, string key)
    {
        return raw.TryGetValue(key, out object? val) && val is bool b ? b : null;
    }

    private static Timestamp? ReadTimestamp(IDictionary<string, object?> raw, string key)
    {
        if (!raw.TryGetValue(key, out object? val) || val is null)
        {
            return null;
        }

        return val switch
        {
            Timestamp ts => ts,
            DateTime dt => Timestamp.FromDateTime(dt.Kind == DateTimeKind.Utc ? dt : dt.ToUniversalTime()),
            _ => null
        };
    }

    private static List<string>? ReadStringList(IDictionary<string, object?> raw, string key)
    {
        if (!raw.TryGetValue(key, out object? val) || val is not IEnumerable<object?> items)
        {
            return null;
        }

        var list = new List<string>();
        foreach (object? item in items)
        {
            if (item is string s)
            {
                list.Add(s);
            }
        }

        return list;
    }

    private static List<BlocklistSource>? ReadBlocklistSources(IDictionary<string, object?> raw, string key)
    {
        if (!raw.TryGetValue(key, out object? val) || val is not IEnumerable<object?> items)
        {
            return null;
        }

        var list = new List<BlocklistSource>();
        foreach (object? item in items)
        {
            if (item is IDictionary<string, object?> map)
            {
                list.Add(new BlocklistSource
                {
                    Category = ReadString(map, "category", string.Empty),
                    Url = ReadString(map, "url", string.Empty)
                });
            }
        }

        return list;
    }

    private static Dictionary<string, int> ReadIntMap(IDictionary<string, object?> raw, string key)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!raw.TryGetValue(key, out object? val) || val is not IDictionary<string, object?> map)
        {
            return result;
        }

        foreach ((string mapKey, object? mapVal) in map)
        {
            if (string.IsNullOrEmpty(mapKey))
            {
                continue;
            }

            result[mapKey] = mapVal switch
            {
                int i => i,
                long l => (int)Math.Clamp(l, int.MinValue, int.MaxValue),
                double d => (int)Math.Clamp(Math.Round(d), int.MinValue, int.MaxValue),
                _ => 0
            };
        }

        return result;
    }

    private static Dictionary<string, DailyHistoryEntry> ReadWeeklyHistory(IDictionary<string, object?> raw, string key)
    {
        var result = new Dictionary<string, DailyHistoryEntry>(StringComparer.Ordinal);
        if (!raw.TryGetValue(key, out object? val) || val is not IDictionary<string, object?> map)
        {
            return result;
        }

        foreach ((string dateKey, object? entryObj) in map)
        {
            if (string.IsNullOrWhiteSpace(dateKey) || entryObj is not IDictionary<string, object?> entryMap)
            {
                continue;
            }

            result[dateKey] = new DailyHistoryEntry
            {
                ActiveSeconds = ReadInt(entryMap, "activeSeconds", 0),
                BlockedCount = ReadInt(entryMap, "blockedCount", 0),
                AppUsage = ReadIntMap(entryMap, "appUsage")
            };
        }

        return result;
    }

    private static List<FocusScheduleItem> ReadFocusSchedules(IDictionary<string, object?> raw, string key)
    {
        var result = new List<FocusScheduleItem>();
        if (!raw.TryGetValue(key, out object? val) || val is not IEnumerable<object?> items)
        {
            return result;
        }

        foreach (object? item in items)
        {
            if (item is not IDictionary<string, object?> map)
            {
                continue;
            }

            var days = new List<int>();
            if (map.TryGetValue("daysOfWeek", out object? daysObj) && daysObj is IEnumerable<object?> dayItems)
            {
                foreach (object? d in dayItems)
                {
                    if (d is long l)
                    {
                        days.Add((int)l);
                    }
                    else if (d is int i)
                    {
                        days.Add(i);
                    }
                }
            }

            result.Add(new FocusScheduleItem
            {
                Id = ReadString(map, "id", string.Empty),
                Name = ReadString(map, "name", string.Empty),
                DaysOfWeek = days,
                StartTime = ReadString(map, "startTime", string.Empty),
                EndTime = ReadString(map, "endTime", string.Empty),
                Enabled = ReadBool(map, "enabled", true)
            });
        }

        return result;
    }

    private static WeeklyDigest? ReadWeeklyDigest(IDictionary<string, object?> raw, string key)
    {
        if (!raw.TryGetValue(key, out object? val) || val is not IDictionary<string, object?> map)
        {
            return null;
        }

        return new WeeklyDigest
        {
            WeekLabel = ReadString(map, "weekLabel", string.Empty),
            TotalActiveMinutes = ReadInt(map, "totalActiveMinutes", 0),
            DiffPercent = ReadInt(map, "diffPercent", 0),
            RewardBankMinutes = ReadInt(map, "rewardBankMinutes", 0),
            BlockedCount = ReadInt(map, "blockedCount", 0),
            SecurityAlertCount = ReadInt(map, "securityAlertCount", 0),
            GeneratedAt = ReadTimestamp(map, "generatedAt")
        };
    }

    private static TodayOverride? ReadTodayOverride(IDictionary<string, object?> raw, string key)
    {
        if (!raw.TryGetValue(key, out object? val) || val is not IDictionary<string, object?> map)
        {
            return null;
        }

        return new TodayOverride
        {
            Date = ReadString(map, "date", string.Empty),
            ExtraQuotaMinutes = ReadInt(map, "extraQuotaMinutes", 0),
            BedtimeExtensionMinutes = ReadInt(map, "bedtimeExtensionMinutes", 0),
            DisableBedtimeToday = ReadBool(map, "disableBedtimeToday", false),
            UpdatedBy = ReadNullableString(map, "updatedBy")
        };
    }

    private static List<ApprovalRequest> ReadApprovalRequests(IDictionary<string, object?> raw, string key)
    {
        var result = new List<ApprovalRequest>();
        if (!raw.TryGetValue(key, out object? val) || val is not IEnumerable<object?> items)
        {
            return result;
        }

        foreach (object? item in items)
        {
            if (item is not IDictionary<string, object?> map)
            {
                continue;
            }

            string status = ReadString(map, "status", ApprovalRequest.StatusPending);
            if (string.IsNullOrWhiteSpace(status))
            {
                status = ApprovalRequest.StatusPending;
            }

            result.Add(new ApprovalRequest
            {
                RequestId = ReadString(map, "requestId", string.Empty),
                Type = ReadString(map, "type", string.Empty),
                Target = ReadString(map, "target", string.Empty),
                FileSha256 = ReadNullableString(map, "fileSha256"),
                Reason = ReadNullableString(map, "reason"),
                CreatedAtUtc = ReadTimestamp(map, "createdAtUtc"),
                Status = status,
                ResolvedBy = ReadNullableString(map, "resolvedBy"),
                ResolvedAtUtc = ReadTimestamp(map, "resolvedAtUtc")
            });
        }

        return result;
    }
}
