using HamProgramAutoUpdate.Services.Updaters.Programs;
using Xunit;

namespace HamProgramAutoUpdate.Tests;

public class FldigiSetupFileTests
{
    // The links on w1hkj.org/files/flrig/ as of 2026-12-29 (the visible text is cut off by the listing).
    private const string FlrigPage = """
        <a href="flrig-2.1.00.dmg">flrig-2.1.00.dmg</a>
        <a href="flrig-2.1.00.tar.gz">flrig-2.1.00.tar.gz</a>
        <a href="flrig-2.1.00_setup_32.exe">flrig-2.1.00_setup_3..&gt;</a>
        <a href="flrig-2.1.00_setup_64.exe">flrig-2.1.00_setup_6..&gt;</a>
        <a href="flrig-help.pdf">flrig-help.pdf</a>
        """;

    [Fact]
    public void Flrig_with_split_installers_picks_the_64_bit_file_on_64_bit_windows()
    {
        var (version, file) = FldigiUpdater.PickSetupFile(FlrigPage, "flrig", is64BitOs: true);
        Assert.Equal("2.1.00", version);
        Assert.Equal("flrig-2.1.00_setup_64.exe", file);
    }

    [Fact]
    public void Flrig_with_split_installers_picks_the_32_bit_file_on_32_bit_windows()
    {
        var (_, file) = FldigiUpdater.PickSetupFile(FlrigPage, "flrig", is64BitOs: false);
        Assert.Equal("flrig-2.1.00_setup_32.exe", file);
    }

    [Fact]
    public void Plain_setup_file_is_still_found()
    {
        var page = """<a href="fldigi-4.2.13_setup.exe">fldigi-4.2.13_setup.exe</a>""";
        var (version, file) = FldigiUpdater.PickSetupFile(page, "fldigi", is64BitOs: true);
        Assert.Equal("4.2.13", version);
        Assert.Equal("fldigi-4.2.13_setup.exe", file);
    }

    [Fact]
    public void Plain_setup_file_wins_over_the_bit_specific_ones_for_the_same_version()
    {
        var page = """
            <a href="flrig-2.1.00_setup_64.exe">x</a>
            <a href="flrig-2.1.00_setup.exe">x</a>
            <a href="flrig-2.1.00_setup_32.exe">x</a>
            """;
        Assert.Equal("flrig-2.1.00_setup.exe", FldigiUpdater.PickSetupFile(page, "flrig", true).fileName);
    }

    [Fact]
    public void Newest_version_wins_even_if_an_older_one_has_a_better_file_name()
    {
        var page = """
            <a href="flrig-2.0.13_setup.exe">x</a>
            <a href="flrig-2.1.00_setup_32.exe">x</a>
            """;
        var (version, file) = FldigiUpdater.PickSetupFile(page, "flrig", true);
        Assert.Equal("2.1.00", version);
        Assert.Equal("flrig-2.1.00_setup_32.exe", file);
    }

    [Fact]
    public void Other_programs_files_and_non_setup_links_are_ignored()
    {
        var page = """
            <a href="flamp-2.2.14_setup.exe">x</a>
            <a href="flrig-2.1.00.tar.gz">x</a>
            <a href="flrig-help.zip">x</a>
            """;
        var (version, file) = FldigiUpdater.PickSetupFile(page, "flrig", true);
        Assert.Null(version);
        Assert.Null(file);
    }
}
