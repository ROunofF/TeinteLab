using System.ComponentModel;
using System.Runtime.InteropServices;
using TeinteLab.Color;
using TeinteLab.Windows.Interop;

namespace TeinteLab.Windows.Displays;

/// <summary>
/// Applies gamma ramps to a physical monitor through SetDeviceGammaRamp, giving
/// live feedback while the user drags the adjustment sliders. The ramp is
/// session state: it disappears on sign-out or driver reset, which is why the
/// committed path remains the ICC profile. The ramp a monitor already had, such
/// as a calibration, is kept under the preview and restored afterwards.
/// </summary>
public static class GammaRampService
{
    private static readonly GammaRampBackup Backup = new();

    // Ramp each monitor had before its current preview, by GDI device name.
    private static readonly Dictionary<string, ushort[]> Calibrations =
        new(StringComparer.OrdinalIgnoreCase);

    private static ushort[]? _identity;

    /// <summary>Outcome of applying a live gamma ramp preview.</summary>
    public enum LiveApplyResult
    {
        Applied,
        ClampedToDriverLimits,
    }

    /// <summary>
    /// Previews <paramref name="settings"/> on a monitor whose active ICC
    /// profile already carries <paramref name="applied"/>, blending toward no
    /// change if Windows rejects an extreme curve (for example when a channel
    /// endpoint drops below 32768). Throws only if the driver rejects every ramp.
    /// </summary>
    public static LiveApplyResult ApplyLive(
        string gdiDeviceName,
        AdjustmentSettings settings,
        AdjustmentSettings applied)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(applied);

        if (!Calibrations.TryGetValue(gdiDeviceName, out var calibration))
        {
            calibration = ReadRamp(gdiDeviceName) ?? Identity;
            Calibrations[gdiDeviceName] = calibration;
            Backup.Save(gdiDeviceName, calibration);
        }

        var target = GammaRampBuilder.BuildRelative(settings, applied);
        try
        {
            ApplyRamp(gdiDeviceName, GammaRampBuilder.Compose(target, calibration));
            return LiveApplyResult.Applied;
        }
        catch (Win32Exception)
        {
            // Verify that the display accepts gamma ramps at all before
            // searching for the closest driver-accepted curve.
            ApplyRamp(gdiDeviceName, calibration);

            var low = 0.0;
            var high = 1.0;
            ushort[]? best = null;
            for (var step = 0; step < 6; step++)
            {
                var mid = (low + high) * 0.5;
                var candidate = GammaRampBuilder.Compose(BlendWithIdentity(target, mid), calibration);
                try
                {
                    ApplyRamp(gdiDeviceName, candidate);
                    best = candidate;
                    low = mid;
                }
                catch (Win32Exception)
                {
                    high = mid;
                }
            }

            if (best is not null)
            {
                ApplyRamp(gdiDeviceName, best);
            }

            return LiveApplyResult.ClampedToDriverLimits;
        }
    }

    private static ushort[] BlendWithIdentity(ushort[] target, double weight)
    {
        var identity = Identity;
        var blended = new ushort[target.Length];
        for (var i = 0; i < target.Length; i++)
        {
            var value = identity[i] + ((target[i] - identity[i]) * weight);
            blended[i] = (ushort)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 65535);
        }

        return blended;
    }

    /// <summary>
    /// Ends the preview on one monitor and restores the ramp it had before,
    /// including after a session that was killed during a preview. Without a
    /// preview the monitor is left alone.
    /// </summary>
    public static void EndPreview(string gdiDeviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gdiDeviceName);

        if (!Calibrations.Remove(gdiDeviceName, out var calibration))
        {
            var lastBoot = DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
            calibration = Backup.TryLoad(gdiDeviceName, lastBoot);
        }

        try
        {
            if (calibration is not null)
            {
                ApplyRamp(gdiDeviceName, calibration);
            }
        }
        finally
        {
            Backup.Delete(gdiDeviceName);
        }
    }

    private static ushort[] Identity => _identity ??= GammaRampBuilder.BuildIdentity();

    /// <summary>
    /// Returns the monitor's current ramp, or <see langword="null"/> when the
    /// driver does not report a usable one.
    /// </summary>
    public static ushort[]? ReadRamp(string gdiDeviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gdiDeviceName);

        var hdc = User32Native.CreateDC("DISPLAY", gdiDeviceName, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero)
        {
            return null;
        }

        var ramp = new ushort[GammaRampBuilder.TotalEntries];
        var handle = GCHandle.Alloc(ramp, GCHandleType.Pinned);
        try
        {
            if (!User32Native.GetDeviceGammaRamp(hdc, handle.AddrOfPinnedObject()))
            {
                return null;
            }
        }
        finally
        {
            handle.Free();
            User32Native.DeleteDC(hdc);
        }

        // Some drivers report success with an empty ramp: restoring it would
        // turn the screen black.
        for (var channel = 0; channel < 3; channel++)
        {
            var first = ramp[channel * GammaRampBuilder.EntriesPerChannel];
            var last = ramp[((channel + 1) * GammaRampBuilder.EntriesPerChannel) - 1];
            if (last <= first)
            {
                return null;
            }
        }

        return ramp;
    }

    private static void ApplyRamp(string gdiDeviceName, ushort[] ramp)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gdiDeviceName);
        ArgumentNullException.ThrowIfNull(ramp);

        if (ramp.Length != GammaRampBuilder.TotalEntries)
        {
            throw new ArgumentException($"La rampe doit contenir {GammaRampBuilder.TotalEntries} entrées.", nameof(ramp));
        }

        var hdc = User32Native.CreateDC("DISPLAY", gdiDeviceName, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Impossible d'ouvrir {gdiDeviceName}.");
        }

        // SetDeviceGammaRamp reads a flat array of three 256-entry WORD ramps;
        // pinning the managed array avoids an intermediate unmanaged copy.
        var handle = GCHandle.Alloc(ramp, GCHandleType.Pinned);
        try
        {
            if (!User32Native.SetDeviceGammaRamp(hdc, handle.AddrOfPinnedObject()))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"SetDeviceGammaRamp a échoué sur {gdiDeviceName}.");
            }
        }
        finally
        {
            handle.Free();
            User32Native.DeleteDC(hdc);
        }
    }
}
