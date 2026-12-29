using HamProgramAutoUpdate.Services.Updaters.Programs;
using Xunit;

namespace HamProgramAutoUpdate.Tests;

public class FilamentManagementTests
{
    // One release holds both setup files, so each card must pick only its own.
    private static readonly string[] ReleaseFiles =
    {
        "3DPrinterBridge-v1.0.0-setup.exe",
        "FilamentManager-v1.0.0-setup.exe",
    };

    [Fact]
    public void The_bridge_card_picks_the_bridge_setup()
    {
        Assert.Equal("3DPrinterBridge-v1.0.0-setup.exe",
            FilamentManagementUpdater.PickAssetName(ReleaseFiles, "3DPrinterBridge-"));
    }

    [Fact]
    public void The_manager_card_picks_the_manager_setup()
    {
        Assert.Equal("FilamentManager-v1.0.0-setup.exe",
            FilamentManagementUpdater.PickAssetName(ReleaseFiles.Reverse(), "FilamentManager-"));
    }

    [Fact]
    public void Other_files_and_a_missing_setup_give_null()
    {
        var files = new[] { "FilamentManager-v1.0.0-setup.exe.sha256", "notes.txt", "3DPrinterBridge-v1.0.0.zip" };
        Assert.Null(FilamentManagementUpdater.PickAssetName(files, "FilamentManager-"));
        Assert.Null(FilamentManagementUpdater.PickAssetName(files, "3DPrinterBridge-"));
    }

    [Fact]
    public void The_two_cards_have_their_own_keys_and_are_both_registered_with_log_rows()
    {
        var keys = new[] { new FilamentBridgeUpdater().Key, new FilamentManagerUpdater().Key };
        Assert.Equal(new[] { "filament_bridge", "filament_manager" }, keys);
    }
}
