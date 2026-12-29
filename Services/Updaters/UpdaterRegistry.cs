using HamProgramAutoUpdate.Services.Updaters.Programs;

namespace HamProgramAutoUpdate.Services.Updaters;

/// <summary>The one instance of every program's updater, keyed the same way
/// as UpdaterCatalog.Entries.</summary>
public static class UpdaterRegistry
{
    public static readonly IReadOnlyDictionary<string, IProgramUpdater> All =
        new IProgramUpdater[]
        {
            new AntScope2Updater(),
            new AudacityUpdater(),
            new BktTimeSyncUpdater(),
            new CallsignLookupUpdater(),
            new ChirpUpdater(),
            new ClaudeRepoHubUpdater(),
            new DxccChartsUpdater(),
            new DXPeditionsUpdater(),
            new EchoLinkUpdater(),
            new FilamentBridgeUpdater(),
            new FilamentManagerUpdater(),
            new FldigiUpdater(),
            new GridTrackerUpdater(),
            new HamRadioVSPESwitcherUpdater(),
            new HrdBridgeUpdater(),
            new HrdUpdater(),
            new Js8CallUpdater(),
            new Log4omUpdater(),
            new N1mmUpdater(),
            new N1mmCountyDataToolUpdater(),
            new N1mmMobileCountyAutomationUpdater(),
            new N3fjpUpdater(),
            new NetLoggerUpdater(),
            new PotaUpdater(),
            new PotaAwardUpdater(),
            new PotaOfflineMapsUpdater(),
            new QslSubmissionsUpdater(),
            new RealVncUpdater(),
            new RtSystemsUpdater(),
            new StationIdTimerUpdater(),
            new TqslUpdater(),
            new VaraUpdater(),
            new VoiceKeyerUpdater(),
            new WinlinkExpressUpdater(),
            new WsjtxUpdater(),
            new WsjtxImprovedUpdater(),
        }.ToDictionary(u => u.Key);

    public static IProgramUpdater? Find(string key) => All.GetValueOrDefault(key);
}
