using System.Runtime.InteropServices;
using System.Text;

namespace HamProgramAutoUpdate.Services.Updaters.Shared;

/// <summary>Reads one value from an .msi file's Property table (for example
/// ProductVersion) without installing it.</summary>
public static class MsiProperties
{
    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    private static extern uint MsiOpenDatabaseW(string path, IntPtr persist, out IntPtr db);

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    private static extern uint MsiDatabaseOpenViewW(IntPtr db, string query, out IntPtr view);

    [DllImport("msi.dll")]
    private static extern uint MsiViewExecute(IntPtr view, IntPtr record);

    [DllImport("msi.dll")]
    private static extern uint MsiViewFetch(IntPtr view, out IntPtr record);

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    private static extern uint MsiRecordGetStringW(IntPtr record, uint field, StringBuilder buffer, ref uint size);

    [DllImport("msi.dll")]
    private static extern uint MsiCloseHandle(IntPtr handle);

    /// <summary>The property's value, or null if the file or property can't be read.</summary>
    public static string? Read(string msiPath, string property)
    {
        IntPtr db = IntPtr.Zero, view = IntPtr.Zero, record = IntPtr.Zero;
        try
        {
            if (MsiOpenDatabaseW(msiPath, IntPtr.Zero, out db) != 0) return null;
            if (MsiDatabaseOpenViewW(db, $"SELECT `Value` FROM `Property` WHERE `Property`='{property}'", out view) != 0) return null;
            if (MsiViewExecute(view, IntPtr.Zero) != 0) return null;
            if (MsiViewFetch(view, out record) != 0) return null;

            uint size = 256;
            var buffer = new StringBuilder((int)size);
            return MsiRecordGetStringW(record, 1, buffer, ref size) == 0 ? buffer.ToString() : null;
        }
        finally
        {
            if (record != IntPtr.Zero) MsiCloseHandle(record);
            if (view != IntPtr.Zero) MsiCloseHandle(view);
            if (db != IntPtr.Zero) MsiCloseHandle(db);
        }
    }
}
