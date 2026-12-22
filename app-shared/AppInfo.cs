// The app's names and its GitHub page. The installer build and the release workflow read this file too,
// so keep each value on its own line in this form.
namespace PCMonitor
{
    public static class AppInfo
    {
        // The name people see. It is also the Start menu, start-with-Windows and scheduled task entry.
        public const string Name = "Never60Hz";

        // The same name for files, folders and the registry. After the first public release, changing either name
        // would leave people's old settings and entries behind.
        public const string Id = "Never60Hz";

        // "owner/name" of the public GitHub page. If empty, the update button says there is no page yet.
        public const string Repo = "Never60Hz/Never60Hz";
    }
}
