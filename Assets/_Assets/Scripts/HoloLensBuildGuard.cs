using UnityEngine;
using UnityEngine.XR.Management;

/// <summary>
/// Central place for small platform guards used by the HoloLens demo path.
/// </summary>
public static class HoloLensBuildGuard
{
    private static bool _loggedRuntimeGuard;
    private static bool _attemptedXRStartup;

    public static bool IsHoloLensOrUwpBuild
    {
        get
        {
#if WINDOWS_UWP || UNITY_WSA
            return true;
#else
            return false;
#endif
        }
    }

    public static bool IsEditor
    {
        get
        {
#if UNITY_EDITOR
            return true;
#else
            return false;
#endif
        }
    }

    public static void ApplyRuntimeGuards()
    {
        EnsureXRSubsystemsStartedIfNeeded();

        if (_loggedRuntimeGuard)
            return;

        _loggedRuntimeGuard = true;
        Debug.Log(GetDemoStatusMessage());
    }

    public static void EnsureXRSubsystemsStartedIfNeeded()
    {
#if (WINDOWS_UWP || UNITY_WSA) && !UNITY_EDITOR
        if (_attemptedXRStartup)
            return;

        _attemptedXRStartup = true;

        XRGeneralSettings settings = XRGeneralSettings.Instance;
        if (settings == null || settings.Manager == null)
        {
            Debug.LogWarning("[HoloLensBuildGuard] XR General Settings are unavailable; HoloLens hand input may not initialize.");
            return;
        }

        XRManagerSettings manager = settings.Manager;
        if (manager.activeLoader == null)
            manager.InitializeLoaderSync();

        if (manager.activeLoader != null)
        {
            manager.StartSubsystems();
            Debug.Log("[HoloLensBuildGuard] XR loader initialized and subsystems started for UWP/HoloLens.");
        }
        else
        {
            Debug.LogWarning("[HoloLensBuildGuard] No active XR loader after initialization; verify UWP OpenXR settings.");
        }
#endif
    }

    public static string GetDemoStatusMessage()
    {
        if (IsHoloLensOrUwpBuild)
            return "HoloLens hand input ready. Use hand ray + pinch to select.";

        if (IsEditor)
            return "HoloLens hand input ready. Use XR simulation or hand ray + pinch to select.";

        return "XR hand input ready. Use ray/select to interact.";
    }

    public static bool IsLocalhostEndpoint(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        string lower = url.Trim().ToLowerInvariant();
        return lower.Contains("localhost") ||
               lower.Contains("127.0.0.1") ||
               lower.Contains("[::1]") ||
               lower.Contains("://::1");
    }

    public static bool ShouldSkipLocalhostLlmOnDevice(string url)
    {
        return IsHoloLensOrUwpBuild && !IsEditor && IsLocalhostEndpoint(url);
    }

    public static string LlmUnavailableStatus =>
        "LLM endpoint unavailable: using local fallback commands.";

    public static string SpeechUnavailableStatus =>
        "Speech unavailable on this platform.";
}
