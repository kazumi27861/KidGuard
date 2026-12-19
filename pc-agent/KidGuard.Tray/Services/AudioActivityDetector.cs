using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace KidGuard.Tray.Services;

/// <summary>
/// Inspects Windows Core Audio WASAPI sessions via NAudio to determine whether a browser process is actively playing audio.
/// </summary>
internal static class AudioActivityDetector
{
    private const float ActivePeakThreshold = 0.001f;

    /// <summary>
    /// Returns true if any active WASAPI render session belonging to <paramref name="processName"/> is outputting audio.
    /// </summary>
    public static bool IsProcessPlayingAudio(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

            SessionCollection sessions = device.AudioSessionManager.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                using AudioSessionControl session = sessions[i];
                if (session.State != AudioSessionState.AudioSessionStateActive)
                {
                    continue;
                }

                if (session.AudioMeterInformation.MasterPeakValue <= ActivePeakThreshold)
                {
                    continue;
                }

                int pid = (int)session.GetProcessID;
                if (pid <= 0)
                {
                    continue;
                }

                try
                {
                    using Process process = Process.GetProcessById(pid);
                    string sessionProcessName = process.ProcessName;
                    if (sessionProcessName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        sessionProcessName = sessionProcessName[..^4];
                    }

                    if (string.Equals(sessionProcessName, processName, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                catch
                {
                    // Ignore transient processes that exited while enumerating audio sessions
                }
            }
        }
        catch
        {
            // No default audio endpoint or WASAPI unavailable
        }

        return false;
    }
}
