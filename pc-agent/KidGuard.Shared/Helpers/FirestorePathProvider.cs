using Google.Cloud.Firestore;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Models;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Resolves Firestore collection and document paths for dual-mode deployment:
/// - "self_hosted" (default, or empty cloudFamilyUid): root paths ("config/global", "devices", "blocked_logs")
/// - "cloud_shared" with non-empty cloudFamilyUid: tenant-scoped paths ("families/{uid}/config/global", "families/{uid}/devices", "families/{uid}/blocked_logs")
/// </summary>
public sealed class FirestorePathProvider
{
    public FirestorePathProvider(string? connectionMode, string? cloudFamilyUid)
    {
        string normalizedMode = string.IsNullOrWhiteSpace(connectionMode)
            ? KidGuardConstants.ConnectionModeSelfHosted
            : connectionMode.Trim().ToLowerInvariant();
        string normalizedUid = NormalizeSegment(cloudFamilyUid);

        IsCloudShared = string.Equals(normalizedMode, KidGuardConstants.ConnectionModeCloudShared, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(normalizedUid);
        ConnectionMode = IsCloudShared
            ? KidGuardConstants.ConnectionModeCloudShared
            : KidGuardConstants.ConnectionModeSelfHosted;
        CloudFamilyUid = IsCloudShared ? normalizedUid : null;
    }

    public static FirestorePathProvider FromLocalConfig(LocalConfig? localConfig)
    {
        return new FirestorePathProvider(localConfig?.ConnectionMode, localConfig?.CloudFamilyUid);
    }

    public string ConnectionMode { get; }

    public string? CloudFamilyUid { get; }

    public bool IsCloudShared { get; }

    public string RootPrefix => IsCloudShared
        ? $"{KidGuardConstants.FamiliesCollection}/{CloudFamilyUid}/"
        : string.Empty;

    public string ConfigCollectionPath => $"{RootPrefix}{KidGuardConstants.ConfigCollection}";

    public string GlobalConfigDocumentPath => $"{ConfigCollectionPath}/{KidGuardConstants.GlobalConfigDocumentId}";

    public string DevicesCollectionPath => $"{RootPrefix}{KidGuardConstants.DevicesCollection}";

    public string BlockedLogsCollectionPath => $"{RootPrefix}{KidGuardConstants.BlockedLogsCollection}";

    public string GetDeviceDocumentPath(string deviceId)
    {
        string cleanDeviceId = RequireSegment(deviceId, nameof(deviceId));
        return $"{DevicesCollectionPath}/{cleanDeviceId}";
    }

    public string GetDeviceCommandsCollectionPath(string deviceId)
    {
        return $"{GetDeviceDocumentPath(deviceId)}/{KidGuardConstants.CommandsSubcollection}";
    }

    public string GetDeviceCommandDocumentPath(string deviceId, string commandId)
    {
        string cleanCommandId = RequireSegment(commandId, nameof(commandId));
        return $"{GetDeviceCommandsCollectionPath(deviceId)}/{cleanCommandId}";
    }

    public string GetDeviceDailyStatsCollectionPath(string deviceId)
    {
        return $"{GetDeviceDocumentPath(deviceId)}/{KidGuardConstants.DailyStatsSubcollection}";
    }

    public string GetDeviceDailyStatDocumentPath(string deviceId, string dateKey)
    {
        string cleanDateKey = RequireSegment(dateKey, nameof(dateKey));
        return $"{GetDeviceDailyStatsCollectionPath(deviceId)}/{cleanDateKey}";
    }

    public DocumentReference GetGlobalConfigDoc(FirestoreDb db)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Document(GlobalConfigDocumentPath);
    }

    public CollectionReference GetDevicesCollection(FirestoreDb db)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Collection(DevicesCollectionPath);
    }

    public DocumentReference GetDeviceDoc(FirestoreDb db, string deviceId)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Document(GetDeviceDocumentPath(deviceId));
    }

    public CollectionReference GetDeviceCommandsCollection(FirestoreDb db, string deviceId)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Collection(GetDeviceCommandsCollectionPath(deviceId));
    }

    public DocumentReference GetDeviceCommandDoc(FirestoreDb db, string deviceId, string commandId)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Document(GetDeviceCommandDocumentPath(deviceId, commandId));
    }

    public CollectionReference GetDeviceDailyStatsCollection(FirestoreDb db, string deviceId)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Collection(GetDeviceDailyStatsCollectionPath(deviceId));
    }

    public DocumentReference GetDeviceDailyStatDoc(FirestoreDb db, string deviceId, string dateKey)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Document(GetDeviceDailyStatDocumentPath(deviceId, dateKey));
    }

    public CollectionReference GetBlockedLogsCollection(FirestoreDb db)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Collection(BlockedLogsCollectionPath);
    }

    public static string ResolveGlobalConfigPath(string? connectionMode, string? cloudFamilyUid) =>
        new FirestorePathProvider(connectionMode, cloudFamilyUid).GlobalConfigDocumentPath;

    public static string ResolveDevicesCollectionPath(string? connectionMode, string? cloudFamilyUid) =>
        new FirestorePathProvider(connectionMode, cloudFamilyUid).DevicesCollectionPath;

    public static string ResolveDeviceDocumentPath(string? connectionMode, string? cloudFamilyUid, string deviceId) =>
        new FirestorePathProvider(connectionMode, cloudFamilyUid).GetDeviceDocumentPath(deviceId);

    public static string ResolveDeviceCommandsPath(string? connectionMode, string? cloudFamilyUid, string deviceId) =>
        new FirestorePathProvider(connectionMode, cloudFamilyUid).GetDeviceCommandsCollectionPath(deviceId);

    public static string ResolveDeviceDailyStatsPath(string? connectionMode, string? cloudFamilyUid, string deviceId) =>
        new FirestorePathProvider(connectionMode, cloudFamilyUid).GetDeviceDailyStatsCollectionPath(deviceId);

    public static string ResolveBlockedLogsPath(string? connectionMode, string? cloudFamilyUid) =>
        new FirestorePathProvider(connectionMode, cloudFamilyUid).BlockedLogsCollectionPath;

    private static string NormalizeSegment(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string trimmed = value.Trim().Trim('/');
        return trimmed.Contains('/') ? string.Empty : trimmed;
    }

    private static string RequireSegment(string value, string paramName)
    {
        string normalized = NormalizeSegment(value);
        if (string.IsNullOrEmpty(normalized))
        {
            throw new ArgumentException("Firestore document identifier must be a non-empty single path segment.", paramName);
        }

        return normalized;
    }
}
