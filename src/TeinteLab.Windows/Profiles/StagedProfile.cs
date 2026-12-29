namespace TeinteLab.Windows.Profiles;

/// <summary>
/// An ICC file written to a temporary directory under its final name, so it can
/// be validated and installed before it replaces the saved copy. Until
/// <see cref="CommitTo"/> is called, the saved profile stays untouched.
/// </summary>
public sealed class StagedProfile : IDisposable
{
    private readonly DirectoryInfo directory;

    public StagedProfile(string fileName, byte[] content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(content);

        // Windows installs a profile under its file name: only the directory
        // may differ from the saved copy.
        directory = Directory.CreateTempSubdirectory("TeinteLab-");
        FilePath = Path.Combine(directory.FullName, fileName);
        File.WriteAllBytes(FilePath, content);
    }

    public string FilePath { get; }

    /// <summary>Replaces the saved copy in <paramref name="targetDirectory"/>.</summary>
    public void CommitTo(string targetDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetDirectory);

        Directory.CreateDirectory(targetDirectory);
        File.Move(FilePath, Path.Combine(targetDirectory, Path.GetFileName(FilePath)), overwrite: true);
    }

    public void Dispose()
    {
        try
        {
            directory.Delete(recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temporary file is harmless.
        }
    }
}
