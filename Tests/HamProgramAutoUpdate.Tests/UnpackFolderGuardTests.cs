using HamProgramAutoUpdate.Services;
using Xunit;

namespace HamProgramAutoUpdate.Tests;

public sealed class UnpackFolderGuardTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"guard_{Guid.NewGuid():N}");

    public void Dispose()
    {
        // The guard holds its files until the test process exits, so the folder may not delete.
        try { Directory.Delete(_root, recursive: true); } catch (Exception) { }
    }

    [Fact]
    public void Only_the_self_extraction_folder_is_guarded()
    {
        Assert.True(UnpackFolderGuard.IsUnpackFolder(@"D:\Scratch\Temp\.net\HamProgramAutoUpdate\AbCdEfGhIjKl\"));
        Assert.False(UnpackFolderGuard.IsUnpackFolder(@"C:\Program Files\K5JSG\HamProgramAutoUpdate\"));
    }

    [Fact]
    public void Held_files_cannot_be_deleted_or_overwritten_but_can_still_be_read()
    {
        var folder = Path.Combine(_root, ".net", "HamProgramAutoUpdate", "AbCdEfGhIjKl");
        Directory.CreateDirectory(folder);
        var dll = Path.Combine(folder, "UIAutomationProvider.dll");
        File.WriteAllText(dll, "x");

        Assert.Equal(1, UnpackFolderGuard.Hold(folder));

        Assert.ThrowsAny<IOException>(() => File.Delete(dll));
        Assert.Equal("x", File.ReadAllText(dll));
    }

    [Fact]
    public void A_folder_that_is_not_an_unpack_folder_is_left_alone()
    {
        var folder = Path.Combine(_root, "install");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "a.dll");
        File.WriteAllText(file, "x");

        Assert.Equal(0, UnpackFolderGuard.Hold(folder));

        File.Delete(file);
        Assert.False(File.Exists(file));
    }
}
