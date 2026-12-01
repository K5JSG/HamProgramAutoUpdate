using HamProgramAutoUpdate.Services.Updaters;
using HamProgramAutoUpdate.Services.Updaters.Programs;
using HamProgramAutoUpdate.Services.Updaters.Shared;
using Xunit;

namespace HamProgramAutoUpdate.Tests;

public class WinlinkVaraTests
{
    private const string VaraListing =
        "<A HREF=\"/VARA%20Products/VARA%20Chat%20v1.4.3%20%20%20setup.zip\">c</A><br>" +
        "<A HREF=\"/VARA%20Products/VARA%20FM%20v4.4.3%20%20setup.zip\">f</A><br>" +
        "<A HREF=\"/VARA%20Products/VARA%20HF%20v4.9.3%20setup.zip\">h</A><br>" +
        "<A HREF=\"/VARA%20Products/VARA%20SAT%20v4.4.5%20%20setup.zip\">s</A><br>" +
        "<A HREF=\"/VARA%20Products/VARA%20Terminal%20v1.2.2%20%20%20setup.zip\">t</A>";

    [Theory]
    [InlineData("VARA Chat", "1.4.3")]
    [InlineData("VARA FM", "4.4.3")]
    [InlineData("VARA HF", "4.9.3")]
    [InlineData("VARA SAT", "4.4.5")]
    [InlineData("VARA Terminal", "1.2.2")]
    public void Each_vara_product_finds_its_own_zip_and_version(string product, string version)
    {
        var zip = VaraUpdater.FindZip(WinlinkDownloads.ParseZipLinks(VaraListing), product);
        Assert.NotNull(zip);
        Assert.Equal(version, WinlinkDownloads.VersionFromName(zip!));
    }

    [Fact]
    public void Installed_vara_exe_version_compares_as_numbers()
    {
        Assert.False(FileVersionHelper.IsNewer("4.9.3", "4.09.0003"));
        Assert.True(FileVersionHelper.IsNewer("4.9.4", "4.09.0003"));
    }

    [Fact]
    public void Winlink_picks_the_highest_version_and_dots_it()
    {
        var zips = WinlinkDownloads.ParseZipLinks(
            "<A HREF=\"/User%20Programs/Winlink_Express_install_1-8-6-0.zip\">a</A>" +
            "<A HREF=\"/User%20Programs/Winlink_Express_install_1-10-0-0.zip\">b</A>" +
            "<A HREF=\"/User%20Programs/Other.zip\">c</A>");
        var (url, version) = WinlinkExpressUpdater.PickLatest(zips);
        Assert.Equal("1.10.0.0", version);
        Assert.EndsWith("Winlink_Express_install_1-10-0-0.zip", url);
    }

    [Fact]
    public void Both_updaters_are_registered_and_in_the_catalog()
    {
        Assert.NotNull(UpdaterRegistry.Find("vara"));
        Assert.NotNull(UpdaterRegistry.Find("winlink"));
    }
}
