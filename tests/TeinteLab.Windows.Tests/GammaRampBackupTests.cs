using TeinteLab.Color;
using TeinteLab.Windows.Displays;
using Xunit;

namespace TeinteLab.Windows.Tests;

public sealed class GammaRampBackupTests : IDisposable
{
    private const string Display = @"\\.\DISPLAY1";
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("TeinteLab-tests-");

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public void RestoresTheRampOfAnInterruptedPreviewUntilDeleted()
    {
        var ramp = GammaRampBuilder.BuildIdentity();
        ramp[10] = 1234;
        Create().Save(Display, ramp);

        Assert.Equal(ramp, Create().TryLoad(Display, DateTime.UtcNow.AddMinutes(-5)));
        Assert.Null(Create().TryLoad(@"\\.\DISPLAY2", DateTime.UtcNow.AddMinutes(-5)));

        Create().Delete(Display);
        Assert.Null(Create().TryLoad(Display, DateTime.UtcNow.AddMinutes(-5)));
    }

    [Fact]
    public void IgnoresABackupFromBeforeTheLastRestart()
    {
        Create().Save(Display, GammaRampBuilder.BuildIdentity());

        Assert.Null(Create().TryLoad(Display, DateTime.UtcNow.AddMinutes(5)));
    }

    [Fact]
    public void IgnoresADamagedBackup()
    {
        File.WriteAllBytes(Path.Combine(directory.FullName, "DISPLAY1.ramp"), [1, 2, 3]);

        Assert.Null(Create().TryLoad(Display, DateTime.UtcNow.AddMinutes(-5)));
    }

    private GammaRampBackup Create() => new(directory.FullName);
}
