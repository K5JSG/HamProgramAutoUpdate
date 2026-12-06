using HamProgramAutoUpdate.Services.Updaters.Programs;
using HamProgramAutoUpdate.Services.Updaters.Shared;
using Xunit;

namespace HamProgramAutoUpdate.Tests;

public class RealVncTests
{
    [Fact]
    public void Cache_matches_only_the_same_etag_with_a_version()
    {
        var info = new RealVncUpdater.LatestInfo("\"abc-4\"", "8.6.2.18");
        Assert.True(info.Matches("\"abc-4\""));
        Assert.False(info.Matches("\"def-4\""));
        Assert.False(info.Matches(""));
        Assert.False(new RealVncUpdater.LatestInfo("\"abc-4\"", "").Matches("\"abc-4\""));
    }

    [Fact]
    public void Cache_round_trips_through_a_file_and_a_bad_file_reads_as_none()
    {
        var path = Path.Combine(Path.GetTempPath(), $"realvnc_cache_{Guid.NewGuid():N}.json");
        try
        {
            new RealVncUpdater.LatestInfo("\"e\"", "8.6.2.18").Save(path);
            Assert.Equal(new RealVncUpdater.LatestInfo("\"e\"", "8.6.2.18"), RealVncUpdater.LatestInfo.Load(path));

            File.WriteAllText(path, "not json");
            Assert.Null(RealVncUpdater.LatestInfo.Load(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Missing_or_unreadable_msi_gives_null()
    {
        Assert.Null(MsiProperties.Read(Path.Combine(Path.GetTempPath(), "no-such-file.msi"), "ProductVersion"));
    }

    [Fact]
    public void Four_part_msi_version_compares_against_the_installed_build()
    {
        Assert.False(FileVersionHelper.IsNewer("8.6.2.18", "8.6.2.18"));
        Assert.True(FileVersionHelper.IsNewer("8.6.3.1", "8.6.2.18"));
        Assert.True(FileVersionHelper.IsNewer("8.6.2.18", "8.4.1.10"));
    }
}
