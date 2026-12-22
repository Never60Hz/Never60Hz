// Starting with Windows, the ordinary way: an entry in the person's own Run key. The app never asks for admin rights.
using System;
using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;

namespace PCMonitor
{
    public static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
            ValueName = AppInfo.Name;
        public static readonly string Exe = Process.GetCurrentProcess().MainModule.FileName;

        public static bool IsAdmin
        {
            get { using (var id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
        }

        // ---------------------------------------------------------------- start with Windows

        public static bool WithWindows
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) if (k == null || k.GetValue(ValueName) == null) return false;
                // Task Manager's "Disable" leaves the entry in place and marks it here with an odd first byte.
                using (var k = Registry.CurrentUser.OpenSubKey(ApprovedKey))
                {
                    var mark = k == null ? null : k.GetValue(ValueName) as byte[];
                    return mark == null || mark.Length == 0 || (mark[0] & 1) == 0;
                }
            }
            set
            {
                if (value) using (var k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true)) if (k != null) k.DeleteValue(ValueName, false);
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(ValueName, "\"" + Exe + "\" --startup");
                    else k.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
