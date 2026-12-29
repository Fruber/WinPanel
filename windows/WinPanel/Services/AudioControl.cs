using System;
using System.Runtime.InteropServices;
using WinPanel.Model;

namespace WinPanel.Services;

/// <summary>Volume e muto del dispositivo audio predefinito (altoparlanti e microfono) tramite Core Audio.</summary>
public static class AudioControl
{
    enum EDataFlow { eRender, eCapture, eAll }
    enum ERole { eConsole, eMultimedia, eCommunications }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(EDataFlow dataFlow, int dwStateMask, out IntPtr ppDevices);
        int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr pNotify);
        int UnregisterControlChangeNotify(IntPtr pNotify);
        int GetChannelCount(out uint pnChannelCount);
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        int GetMasterVolumeLevel(out float pfLevelDB);
        int GetMasterVolumeLevelScalar(out float pfLevel);
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    static IAudioEndpointVolume? Endpoint(bool mic)
    {
        try
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (en.GetDefaultAudioEndpoint(mic ? EDataFlow.eCapture : EDataFlow.eRender, ERole.eMultimedia, out var dev) != 0) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            dev.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var o);
            return (IAudioEndpointVolume)o;
        }
        catch { return null; }
    }

    public static int GetVolume()
    {
        var ep = Endpoint(false);
        if (ep == null) return 0;
        ep.GetMasterVolumeLevelScalar(out var v);
        return (int)Math.Round(v * 100);
    }

    public static void SetVolume(int percent)
    {
        var ep = Endpoint(false);
        if (ep == null) return;
        var g = Guid.Empty;
        ep.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, ref g);
        if (percent > 0) ep.SetMute(false, ref g);
    }

    public static void ChangeVolume(int delta) => SetVolume(GetVolume() + delta);

    public static bool GetMute(bool mic = false)
    {
        var ep = Endpoint(mic);
        if (ep == null) return false;
        ep.GetMute(out var m);
        return m;
    }

    public static void SetMute(bool mute, bool mic = false)
    {
        var ep = Endpoint(mic);
        if (ep == null) return;
        var g = Guid.Empty;
        ep.SetMute(mute, ref g);
    }

    public static bool ToggleMute(bool mic = false)
    {
        bool m = !GetMute(mic);
        SetMute(m, mic);
        Log.Write(mic ? (m ? Loc.T("Microfono disattivato", "Microphone off") : Loc.T("Microfono attivato", "Microphone on")) : (m ? Loc.T("Audio muto", "Audio muted") : Loc.T("Audio attivo", "Audio on")));
        return m;
    }
}
