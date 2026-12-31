using System.Diagnostics;
using System.Runtime.InteropServices;
using AuraBarWin.Core.Modules;
using NAudio.CoreAudioApi;

namespace AuraBarWin.Native.Services;

public sealed class WasapiAudioControlService : IAudioControlService
{
    private readonly MMDeviceEnumerator _enumerator = new();

    public IReadOnlyList<AudioEndpointInfo> GetOutputDevices()
    {
        var results = new List<AudioEndpointInfo>();
        try
        {
            string? defaultId = null;
            try
            {
                using var def = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                defaultId = def.ID;
            }
            catch
            {
            }

            foreach (var device in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (device)
                {
                    var vol = (int)Math.Round(device.AudioEndpointVolume.MasterVolumeLevelScalar * 100f);
                    var muted = device.AudioEndpointVolume.Mute;
                    results.Add(new AudioEndpointInfo(device.ID, device.FriendlyName, device.ID == defaultId, vol, muted));
                }
            }
        }
        catch
        {
        }

        return results;
    }

    public void SetDefaultOutputDevice(string deviceId)
    {
        try
        {
            var policyConfig = (IPolicyConfig)new PolicyConfigClient();
            policyConfig.SetDefaultEndpoint(deviceId, ERole.Console);
            policyConfig.SetDefaultEndpoint(deviceId, ERole.Multimedia);
            policyConfig.SetDefaultEndpoint(deviceId, ERole.Communications);
        }
        catch
        {
        }
    }

    public void SetMasterVolume(int percent)
    {
        try
        {
            using var device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var clamped = Math.Clamp(percent, 0, 100);
            device.AudioEndpointVolume.MasterVolumeLevelScalar = clamped / 100f;
            if (clamped > 0 && device.AudioEndpointVolume.Mute)
            {
                device.AudioEndpointVolume.Mute = false;
            }
        }
        catch
        {
        }
    }

    public void AdjustMasterVolume(int deltaPercent)
    {
        try
        {
            using var device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var current = (int)Math.Round(device.AudioEndpointVolume.MasterVolumeLevelScalar * 100f);
            SetMasterVolume(current + deltaPercent);
        }
        catch
        {
        }
    }

    public void SetMasterMute(bool muted)
    {
        try
        {
            using var device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            device.AudioEndpointVolume.Mute = muted;
        }
        catch
        {
        }
    }

    public void ToggleMasterMute()
    {
        try
        {
            using var device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            device.AudioEndpointVolume.Mute = !device.AudioEndpointVolume.Mute;
        }
        catch
        {
        }
    }

    public IReadOnlyList<AudioSessionInfo> GetActiveSessions()
    {
        var sessions = new Dictionary<int, AudioSessionInfo>();
        try
        {
            using var device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var sessionCollection = device.AudioSessionManager.Sessions;
            for (var i = 0; i < sessionCollection.Count; i++)
            {
                var session = sessionCollection[i];
                var pid = (int)session.GetProcessID;
                if (pid <= 0 || sessions.ContainsKey(pid))
                {
                    continue;
                }

                var name = ResolveSessionName(pid, session.DisplayName);
                var vol = (int)Math.Round(session.SimpleAudioVolume.Volume * 100f);
                var muted = session.SimpleAudioVolume.Mute;
                sessions[pid] = new AudioSessionInfo(pid, name, vol, muted);
            }
        }
        catch
        {
        }

        return sessions.Values.OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void SetSessionVolume(int processId, int percent)
    {
        try
        {
            using var device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var sessionCollection = device.AudioSessionManager.Sessions;
            var scalar = Math.Clamp(percent, 0, 100) / 100f;
            for (var i = 0; i < sessionCollection.Count; i++)
            {
                var session = sessionCollection[i];
                if ((int)session.GetProcessID == processId)
                {
                    session.SimpleAudioVolume.Volume = scalar;
                    if (percent > 0 && session.SimpleAudioVolume.Mute)
                    {
                        session.SimpleAudioVolume.Mute = false;
                    }
                }
            }
        }
        catch
        {
        }
    }

    public void SetSessionMute(int processId, bool muted)
    {
        try
        {
            using var device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var sessionCollection = device.AudioSessionManager.Sessions;
            for (var i = 0; i < sessionCollection.Count; i++)
            {
                var session = sessionCollection[i];
                if ((int)session.GetProcessID == processId)
                {
                    session.SimpleAudioVolume.Mute = muted;
                }
            }
        }
        catch
        {
        }
    }

    private static string ResolveSessionName(int pid, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(fallback) &&
            !fallback.StartsWith('@') &&
            !fallback.Equals("Audio Session", StringComparison.OrdinalIgnoreCase))
        {
            return fallback;
        }

        try
        {
            using var proc = Process.GetProcessById(pid);
            var name = proc.ProcessName;
            if (name.Equals("Idle", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("System", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("audiodg", StringComparison.OrdinalIgnoreCase))
            {
                return "系统声音";
            }

            if (name.Equals("msedge", StringComparison.OrdinalIgnoreCase))
            {
                return "Microsoft Edge";
            }

            if (name.Equals("chrome", StringComparison.OrdinalIgnoreCase))
            {
                return "Google Chrome";
            }

            return name;
        }
        catch
        {
            return "系统声音";
        }
    }

    public void Dispose()
    {
        _enumerator.Dispose();
    }

    private enum ERole
    {
        Console = 0,
        Multimedia = 1,
        Communications = 2,
    }

    [ComImport]
    [Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClient
    {
    }

    [Guid("F8679F50-850A-41CF-9C72-430F290290C8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        int GetMixFormat(string pszDeviceName, IntPtr ppFormat);
        int GetDeviceFormat(string pszDeviceName, bool bDefault, IntPtr ppFormat);
        int ResetDeviceFormat(string pszDeviceName);
        int SetDeviceFormat(string pszDeviceName, IntPtr pEndpointFormat, IntPtr mixFormat);
        int GetProcessingPeriod(string pszDeviceName, bool bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
        int SetProcessingPeriod(string pszDeviceName, IntPtr pmftPeriod);
        int GetShareMode(string pszDeviceName, IntPtr pMode);
        int SetShareMode(string pszDeviceName, IntPtr mode);
        int GetPropertyValue(string pszDeviceName, bool bFxStore, IntPtr key, IntPtr pv);
        int SetPropertyValue(string pszDeviceName, bool bFxStore, IntPtr key, IntPtr pv);
        int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, ERole role);
        int SetEndpointVisibility(string pszDeviceName, bool bVisible);
    }
}
