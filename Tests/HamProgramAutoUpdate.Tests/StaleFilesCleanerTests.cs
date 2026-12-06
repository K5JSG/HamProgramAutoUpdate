using HamProgramAutoUpdate.Services;
using Xunit;

namespace HamProgramAutoUpdate.Tests;

public sealed class StaleFilesCleanerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"stale_{Guid.NewGuid():N}");
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    public StaleFilesCleanerTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, recursive: true); } catch (Exception) { } }

    private string Make(string name, DateTime whenUtc)
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "a.dll"), "x");
        Directory.SetCreationTimeUtc(dir, whenUtc);
        Directory.SetLastWriteTimeUtc(dir, whenUtc);
        return dir;
    }

    [Fact]
    public void Old_unused_folders_are_listed_and_everything_doubtful_is_kept()
    {
        var old = Make("Aaaaaaaaaaaa", Now.AddDays(-5));
        var current = Make("Bbbbbbbbbbbb", Now.AddDays(-5));
        var inUse = Make("Cccccccccccc", Now.AddDays(-5));
        var young = Make("Dddddddddddd", Now.AddHours(-3));
        var odd = Make("not-a-hash-folder", Now.AddDays(-5));

        var stale = StaleFilesCleaner.FindStaleUnpackedFolders(
            _root,
            currentBaseDirectory: current + Path.DirectorySeparatorChar,
            loadedFiles: new[] { Path.Combine(inUse, "a.dll") },
            nowUtc: Now);

        Assert.Equal(new[] { old }, stale);
        Assert.Contains(young, Directory.GetDirectories(_root));
        Assert.Contains(odd, Directory.GetDirectories(_root));
    }

    [Fact]
    public void Missing_root_gives_nothing()
    {
        Assert.Empty(StaleFilesCleaner.FindStaleUnpackedFolders(
            Path.Combine(_root, "nope"), _root, Array.Empty<string>(), Now));
    }

    [Fact]
    public void Retired_log_goes_only_when_old_and_other_files_stay()
    {
        var log = Path.Combine(_root, "vspe_updater.log");
        var other = Path.Combine(_root, "chirp_updater.log");
        File.WriteAllText(log, "x");
        File.WriteAllText(other, "x");
        File.SetLastWriteTimeUtc(other, Now.AddDays(-90));

        File.SetLastWriteTimeUtc(log, Now.AddDays(-2));
        Assert.False(StaleFilesCleaner.RemoveRetiredLog(_root, Now));
        Assert.True(File.Exists(log));

        File.SetLastWriteTimeUtc(log, Now.AddDays(-90));
        Assert.True(StaleFilesCleaner.RemoveRetiredLog(_root, Now));
        Assert.False(File.Exists(log));
        Assert.True(File.Exists(other));
    }
}
