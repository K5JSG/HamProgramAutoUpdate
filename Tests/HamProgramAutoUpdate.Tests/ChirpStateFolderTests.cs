using HamProgramAutoUpdate.Services.Updaters.Programs.Chirp;
using Xunit;

namespace HamProgramAutoUpdate.Tests;

public sealed class ChirpStateFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"chirp_state_{Guid.NewGuid():N}");

    public void Dispose() { try { Directory.Delete(_root, recursive: true); } catch (Exception) { } }

    private string MakeState(string name, string build, DateTime written, bool profile = false)
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "last_installed_build.txt");
        File.WriteAllText(file, build);
        File.SetLastWriteTimeUtc(file, written);
        if (profile)
        {
            Directory.CreateDirectory(Path.Combine(dir, "bg_profile"));
            File.WriteAllText(Path.Combine(dir, "bg_profile", "Cookies"), "c");
        }
        return dir;
    }

    [Fact]
    public void Newest_saved_build_wins_and_folders_without_state_are_ignored()
    {
        var older = MakeState("a", "next-20261127", new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc));
        var newer = MakeState("b", "next-20261204", new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc));
        var empty = Path.Combine(_root, "c");
        Directory.CreateDirectory(empty);

        Assert.Equal(newer, ChirpStateFolder.PickNewest(new[] { older, empty, newer, Path.Combine(_root, "missing") }));
        Assert.Null(ChirpStateFolder.PickNewest(new[] { empty }));
    }

    [Fact]
    public void Carry_over_copies_build_and_profile_but_never_overwrites()
    {
        var old = MakeState("old", "next-20261204", DateTime.UtcNow, profile: true);
        var target = Path.Combine(_root, "target");
        Directory.CreateDirectory(target);

        ChirpStateFolder.CarryOver(target, new[] { old });
        Assert.Equal("next-20261204", File.ReadAllText(Path.Combine(target, "last_installed_build.txt")));
        Assert.True(File.Exists(Path.Combine(target, "bg_profile", "Cookies")));

        File.WriteAllText(Path.Combine(target, "last_installed_build.txt"), "next-99999999");
        ChirpStateFolder.CarryOver(target, new[] { old });
        Assert.Equal("next-99999999", File.ReadAllText(Path.Combine(target, "last_installed_build.txt")));
    }

    [Fact]
    public void Carry_over_creates_the_target_only_when_there_is_something_to_copy()
    {
        var old = MakeState("old", "next-20261204", DateTime.UtcNow);
        var target = Path.Combine(_root, "new", "Chirp");

        ChirpStateFolder.CarryOver(target, new[] { Path.Combine(_root, "nope") });
        Assert.False(Directory.Exists(target));

        ChirpStateFolder.CarryOver(target, new[] { old });
        Assert.Equal("next-20261204", File.ReadAllText(Path.Combine(target, "last_installed_build.txt")));
    }

    [Fact]
    public void Carry_over_with_nothing_to_copy_does_nothing()
    {
        var target = Path.Combine(_root, "target");
        Directory.CreateDirectory(target);
        ChirpStateFolder.CarryOver(target, new[] { target, Path.Combine(_root, "nope") });
        Assert.Empty(Directory.GetFileSystemEntries(target));
    }
}
