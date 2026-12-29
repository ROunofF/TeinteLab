using TeinteLab.Windows.Profiles;
using Xunit;

namespace TeinteLab.Windows.Tests;

public sealed class StagedProfileTests : IDisposable
{
    private const string FileName = "TeinteLab_test.icc";
    private readonly DirectoryInfo saved = Directory.CreateTempSubdirectory("TeinteLab-tests-");

    private string SavedPath => Path.Combine(saved.FullName, FileName);

    public void Dispose() => saved.Delete(recursive: true);

    [Fact]
    public void CancelledUpdateKeepsTheSavedProfile()
    {
        File.WriteAllBytes(SavedPath, [1]);

        string stagedPath;
        using (var staged = new StagedProfile(FileName, [2]))
        {
            stagedPath = staged.FilePath;
            Assert.Equal(FileName, Path.GetFileName(stagedPath));
            Assert.Equal([2], File.ReadAllBytes(stagedPath));
        }

        Assert.Equal([1], File.ReadAllBytes(SavedPath));
        Assert.False(Directory.Exists(Path.GetDirectoryName(stagedPath)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CommitReplacesOrCreatesTheSavedProfile(bool exists)
    {
        if (exists)
        {
            File.WriteAllBytes(SavedPath, [1]);
        }

        using (var staged = new StagedProfile(FileName, [2]))
        {
            staged.CommitTo(saved.FullName);
        }

        Assert.Equal([2], File.ReadAllBytes(SavedPath));
    }
}
