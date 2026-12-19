using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KidGuard.Shared.Constants;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Shared runtime state persisted atomically between KidGuard.Tray and KidGuard.Service.
/// </summary>
public sealed class RuntimeState
{
    [JsonPropertyName("parentModeUntilUtc")]
    public DateTime? ParentModeUntilUtc { get; set; }

    [JsonPropertyName("focusModeUntilUtc")]
    public DateTime? FocusModeUntilUtc { get; set; }

    [JsonPropertyName("timeOffsetSeconds")]
    public double TimeOffsetSeconds { get; set; }

    [JsonPropertyName("allowEducationalYoutubeInFocus")]
    public bool AllowEducationalYoutubeInFocus { get; set; }

    [JsonPropertyName("isAutoFocusScheduleActive")]
    public bool IsAutoFocusScheduleActive { get; set; }
}

/// <summary>
/// Provides lock-free atomic write and safe read helpers for <see cref="RuntimeState"/> at
/// <see cref="KidGuardConstants.RuntimeStatePath"/>.
/// </summary>
public static class RuntimeStateManager
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };
    private static readonly object WriteLock = new();

    /// <summary>
    /// Atomically writes <paramref name="state"/> via a temporary file followed by move/replace so
    /// Service and Tray never encounter partial writes or file-lock contention.
    /// </summary>
    public static void WriteAtomic(RuntimeState state, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(state);

        string targetPath = string.IsNullOrWhiteSpace(path)
            ? KidGuardConstants.RuntimeStatePath
            : path;
        string? directory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = targetPath + ".tmp";
        string json = JsonSerializer.Serialize(state, JsonOptions);

        lock (WriteLock)
        {
            File.WriteAllText(tempPath, json, Utf8NoBom);

            try
            {
                File.Move(tempPath, targetPath, overwrite: true);
            }
            catch (IOException)
            {
                if (File.Exists(targetPath))
                {
                    File.Replace(tempPath, targetPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                }
                else
                {
                    throw;
                }
            }
        }
    }

    /// <summary>
    /// Safely reads <see cref="RuntimeState"/> from disk, returning a default instance if missing or unreadable.
    /// </summary>
    public static RuntimeState ReadOrDefault(string? path = null)
    {
        string targetPath = string.IsNullOrWhiteSpace(path)
            ? KidGuardConstants.RuntimeStatePath
            : path;

        try
        {
            if (!File.Exists(targetPath))
            {
                return new RuntimeState();
            }

            using var stream = new FileStream(
                targetPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string json = reader.ReadToEnd();
            if (string.IsNullOrWhiteSpace(json))
            {
                return new RuntimeState();
            }

            return JsonSerializer.Deserialize<RuntimeState>(json, JsonOptions) ?? new RuntimeState();
        }
        catch
        {
            return new RuntimeState();
        }
    }
}
