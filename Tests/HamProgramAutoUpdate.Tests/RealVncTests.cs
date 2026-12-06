using HamProgramAutoUpdate.Services.Updaters.Programs;
using HamProgramAutoUpdate.Services.Updaters.Shared;
using Xunit;

namespace HamProgramAutoUpdate.Tests;

public class RealVncTests
{
    private const string Page =
        "<a href=\"https://downloads.realvnc.com/download/file/realvnc-connect-viewer/RealVNC-Connect-Viewer-8.6.2-Windows-en.msi\">v</a>" +
        "<a href=\"https://downloads.realvnc.com/download/file/realvnc-connect/RealVNC-Connect-8.6.2-Windows.msi.zip\">z</a>" +
        "<a href=\"https://downloads.realvnc.com/download/file/realvnc-connect/RealVNC-Connect-8.6.2-Windows-en.msi\">m</a>" +
        "<a href=\"https://downloads.realvnc.com/download/file/realvnc-connect/RealVNC-Connect-Latest-Windows-en.msi\">l</a>";

    [Fact]
    public void Picks_the_combined_installer_version_and_ignores_viewer_zip_and_latest_links()
    {
        Assert.Equal("8.6.2", RealVncUpdater.PickLatest(Page));
    }

    [Fact]
    public void Picks_the_highest_when_several_are_listed()
    {
        var page = Page + "<a href=\"x/RealVNC-Connect-8.10.0-Windows-en.msi\">n</a>";
        Assert.Equal("8.10.0", RealVncUpdater.PickLatest(page));
    }

    [Fact]
    public void No_installer_on_the_page_gives_null()
    {
        Assert.Null(RealVncUpdater.PickLatest("<html>nothing</html>"));
    }

    [Fact]
    public void Installed_build_number_does_not_count_as_older_than_the_page_version()
    {
        Assert.False(FileVersionHelper.IsNewer("8.6.2", "8.6.2.18"));
        Assert.True(FileVersionHelper.IsNewer("8.6.3", "8.6.2.18"));
    }
}
