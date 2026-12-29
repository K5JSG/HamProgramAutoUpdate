using HamProgramAutoUpdate.Services.Updaters.Shared;
using Xunit;

namespace HamProgramAutoUpdate.Tests;

public sealed class SharedTokenTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"shared_token_{Guid.NewGuid():N}");
    private readonly UpdaterLog _log;

    public SharedTokenTests()
    {
        Directory.CreateDirectory(_dir);
        _log = new UpdaterLog(Path.Combine(_dir, "test.log"));
    }

    public void Dispose()
    {
        _log.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (Exception) { }
    }

    private string File_(string name, string? content)
    {
        var path = Path.Combine(_dir, name);
        if (content is not null) File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void The_shared_token_wins_over_the_cards_own_file_and_the_fallbacks()
    {
        var shared = File_("shared.json", "shared-token");
        var own = File_("own.json", "own-token");
        var other = File_("other.json", "other-token");
        Assert.Equal("shared-token", PrivateGitHubRepo.ResolveToken(shared, _log, own, other));
    }

    [Fact]
    public void Without_a_shared_file_the_cards_own_file_is_used_then_the_fallbacks_in_order()
    {
        var shared = File_("missing_shared.json", null);
        var own = File_("missing_own.json", null);
        var first = File_("first.json", "first-token");
        var second = File_("second.json", "second-token");
        Assert.Equal("first-token", PrivateGitHubRepo.ResolveToken(shared, _log, own, first, second));

        File.WriteAllText(own, "own-token");
        Assert.Equal("own-token", PrivateGitHubRepo.ResolveToken(shared, _log, own, first, second));
    }

    [Fact]
    public void An_empty_shared_file_is_skipped_and_no_token_anywhere_gives_null()
    {
        var shared = File_("empty_shared.json", "   ");
        var own = File_("no_own.json", null);
        Assert.Null(PrivateGitHubRepo.ResolveToken(shared, _log, own, File_("no_other.json", null)));

        File.WriteAllText(own, "own-token");
        Assert.Equal("own-token", PrivateGitHubRepo.ResolveToken(shared, _log, own));
    }

    [Fact]
    public void The_json_form_of_the_shared_file_is_read()
    {
        var shared = File_("json_shared.json", "{\"GitHubToken\": \"json-token\"}");
        Assert.Equal("json-token", PrivateGitHubRepo.ResolveToken(shared, _log, File_("none.json", null)));
    }

    [Fact]
    public void The_shared_file_name_is_the_one_the_save_tool_writes_for_the_github_readonly_card()
    {
        Assert.Equal("github_readonly_config.json", PrivateGitHubRepo.SharedTokenFileName);
    }
}
