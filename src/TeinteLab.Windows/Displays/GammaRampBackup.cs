using System.Runtime.InteropServices;
using TeinteLab.Color;

namespace TeinteLab.Windows.Displays;

/// <summary>
/// Keeps the ramp a monitor had before a live preview on disk while the preview
/// is running, so the next launch can restore it if the app was killed.
/// </summary>
public sealed class GammaRampBackup
{
    private readonly string directory;

    public GammaRampBackup(string? directory = null)
    {
        this.directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TeinteLab",
            "gamma");
    }

    /// <summary>Saves the ramp. Best effort: a preview must work without it.</summary>
    public void Save(string gdiDeviceName, ushort[] ramp)
    {
        ArgumentNullException.ThrowIfNull(ramp);

        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(GetPath(gdiDeviceName), MemoryMarshal.AsBytes<ushort>(ramp).ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only recovery after a crash is lost.
        }
    }

    /// <summary>
    /// Returns the saved ramp, or <see langword="null"/>. Backups older than
    /// <paramref name="notBefore"/> are ignored: Windows clears gamma ramps on
    /// restart, and display names may have changed.
    /// </summary>
    public ushort[]? TryLoad(string gdiDeviceName, DateTime notBefore)
    {
        try
        {
            var path = GetPath(gdiDeviceName);
            if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < notBefore)
            {
                return null;
            }

            var ramp = MemoryMarshal.Cast<byte, ushort>(File.ReadAllBytes(path)).ToArray();
            return ramp.Length == GammaRampBuilder.TotalEntries ? ramp : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Delete(string gdiDeviceName)
    {
        try
        {
            File.Delete(GetPath(gdiDeviceName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignored after the next restart.
        }
    }

    private string GetPath(string gdiDeviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gdiDeviceName);

        // "\\.\DISPLAY1" -> "DISPLAY1.ramp". Path.GetFileName returns an empty
        // string here, because it reads the whole device name as a root.
        var name = gdiDeviceName[(gdiDeviceName.LastIndexOf('\\') + 1)..];
        return Path.Combine(directory, name + ".ramp");
    }
}
