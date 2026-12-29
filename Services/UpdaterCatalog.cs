namespace HamProgramAutoUpdate.Services;

/// <summary>One tracked program: where its update log lives. The update
/// logic itself lives in Services/Updaters/Programs - see UpdaterRegistry.</summary>
public sealed record UpdaterEntry(
    string Key,
    string DisplayName,
    string RelativeLogPath);

/// <summary>
/// The programs this dashboard tracks.
/// </summary>
public static class UpdaterCatalog
{
    /// <summary>
    /// Where each program's OWN installer/updater historically wrote its log,
    /// back when every updater was a separate standalone script. Still used
    /// to detect a pre-existing install (see PotaUpdater) and as the
    /// one-time migration source in <see cref="LogPath"/> - not where the
    /// dashboard itself writes anymore.
    /// </summary>
    public static string HamRadioDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Documents", "Ham Radio");

    /// <summary>
    /// All logs live together under the installation's shared ProgramData
    /// folder rather than scattered across per-program folders in the
    /// user's Documents, so everything the dashboard manages stays in one
    /// place. Machine-wide (not per-user) because the app itself runs
    /// elevated and the scheduled tasks may run under a different session.
    /// </summary>
    public static string LogDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "HamProgramAutoUpdate", "Logs");

    public static readonly IReadOnlyList<UpdaterEntry> Entries = new List<UpdaterEntry>
    {
        new("antscope2", "AntScope2",
            @"AntScope2 Updater\antscope2_updater.log"),

        new("audacity", "Audacity",
            @"Audacity Updater\audacity_updater.log"),

        new("bkttimesync", "BktTimeSync",
            @"BktTimeSync Updater\bkttimesync_updater.log"),

        new("callsign_lookup", "Callsign Lookup",
            @"Callsign Lookup Updater\callsign_lookup_updater.log"),

        new("chirp", "CHIRP",
            @"Chirp Update Script\chirp_updater.log"),

        new("claude_repo_hub", "Claude Repo Hub",
            @"Claude Repo Hub Updater\claude_repo_hub_updater.log"),

        new("hrd_bridge", "HRD CAT Bridge",
            @"HRD CAT Bridge Updater\hrd_bridge_updater.log"),

        new("filament_bridge", "3D Printer Bridge",
            @"3D Printer Bridge Updater\filament_bridge_updater.log"),

        new("filament_manager", "Filament RFID & Inventory Manager",
            @"Filament Manager Updater\filament_manager_updater.log"),

        new("dxcc_charts", "DXCC Charts",
            @"DXCC Charts Updater\dxcc_charts_updater.log"),

        new("dxpeditions", "DXPeditions Tracker",
            @"DXPeditions Updater\dxpeditions_updater.log"),

        new("echolink", "EchoLink",
            @"EchoLink Updater\echolink_updater.log"),

        new("fldigi", "fldigi",
            @"fldigi Updater\fldigi_updater.log"),

        new("gridtracker", "GridTracker",
            @"Gridtracker Update Script\gridtracker_updater.log"),

        new("vspe_switcher", "HamRadioVSPESwitcher",
            @"HamRadioVSPESwitcher Updater\vspe_switcher_updater.log"),

        new("hrd", "Ham Radio Deluxe",
            @"HRD Update Script\HRD_Update_Script.log"),

        new("js8call", "JS8Call",
            @"JS8Call Updater\js8call_updater.log"),

        new("log4om", "Log4OM",
            @"Log4OM Update Script\log4om_updater.log"),

        new("n1mm", "N1MM Logger+",
            @"N1MM Logger+\N1MM Updater Script\N1MM_Updater.log"),

        new("n1mm_county_data", "N1MM County Data",
            @"N1MM County Data Updater\n1mm_county_data_updater.log"),

        new("n1mm_mobile_county", "N1MM Mobile County Automation",
            @"N1MM Mobile County Automation Updater\n1mm_mobile_county_updater.log"),

        new("n3fjp", "N3FJP Software",
            @"N3FJP Updater\n3fjp_updater.log"),

        new("netlogger", "NetLogger",
            @"Netlogger Update Script\netlogger_updater.log"),

        // Log path kept from before the program's rename (POTA Activator
        // Park Activations -> POTA Activation Tool) so run history carries on.
        new("pota", "POTA Activation Tool",
            @"POTA Activator Parks Activations Updater\POTA_Activator_Parks_Activation.log"),

        new("pota_award", "POTA Award Auto Updater",
            @"POTA Award Auto Updater Updater\pota_award_updater.log"),

        new("pota_offline_maps", "POTA Offline Maps",
            @"POTA Offline Map Updater\pota_offline_maps_updater.log"),

        new("qsl_submissions", "QSL Card Submissions",
            @"QSL Card Submissions Updater\qsl_submissions_updater.log"),

        new("realvnc", "RealVNC Connect",
            @"RealVNC Connect Updater\realvnc_updater.log"),

        new("rt_systems", "RT Systems",
            @"RT Systems Update Script\rt_update_log.log"),

        new("station_id_timer", "Station ID Timer",
            @"Station ID Timer Updater\station_id_timer_updater.log"),

        new("tqsl", "TQSL",
            @"TQSL Updater\tqsl_updater.log"),

        new("vara", "VARA",
            @"VARA Updater\vara_updater.log"),

        new("voice_keyer", "Voice Keyer",
            @"Voice Keyer Updater\voice_keyer_updater.log"),

        new("winlink", "Winlink Express",
            @"Winlink Express Updater\winlink_updater.log"),

        new("wsjtx", "WSJT-X",
            @"WSJTX Update Script\wsjtx_updater.log"),

        new("wsjtx_improved", "WSJT-X Improved",
            @"WSJT-X Improved Update Script\wsjtx_improved_updater.log"),
    };

    /// <summary>
    /// The consolidated path the dashboard reads/writes this program's log
    /// at. On first access after upgrading from a version that still used
    /// per-program folders under Documents\Ham Radio, migrates that old file
    /// in so recent run history isn't lost.
    /// </summary>
    public static string LogPath(UpdaterEntry entry)
    {
        var consolidated = Path.Combine(LogDir, Path.GetFileName(entry.RelativeLogPath));
        MigrateLegacyLog(entry, consolidated);
        return consolidated;
    }

    /// <summary>
    /// One-time move of a pre-existing per-program folder's log into the
    /// consolidated path. Every program's updater (including CHIRP now - see
    /// ChirpUpdater's own migration of its other files) writes straight to
    /// the consolidated path afterward, so this never needs to run twice.
    /// </summary>
    private static void MigrateLegacyLog(UpdaterEntry entry, string consolidatedPath)
    {
        if (File.Exists(consolidatedPath)) return;

        var legacyPath = Path.Combine(HamRadioDir, entry.RelativeLogPath);
        if (!File.Exists(legacyPath)) return;

        try
        {
            Directory.CreateDirectory(LogDir);
            File.Move(legacyPath, consolidatedPath);
        }
        catch (Exception)
        {
            // Best-effort: starting the program with a fresh, empty log is
            // not worth failing over.
        }
    }

    public static UpdaterEntry? Find(string key) =>
        Entries.FirstOrDefault(e => e.Key == key);
}
