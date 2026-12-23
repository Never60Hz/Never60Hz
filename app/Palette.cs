// Dark and light colors. The code and the XAML always name a color by its dark value, and this file knows its light partner,
// so a new row or window works in both without doing anything. A color that isn't listed here looks the same in both.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace PCMonitor
{
    public static class Palette
    {
        public const string Dark = "Dark", Light = "Light", Windows = "Windows";

        static readonly Dictionary<string, string> light = new Dictionary<string, string>
        {
            // surfaces
            { "#111318", "#F1F3F7" },      // window
            { "#1A1E27", "#FFFFFF" },      // title bar, menus, tips
            { "#181B22", "#FFFFFF" },      // rows
            { "#0D0F13", "#FFFFFF" },      // text field
            { "#20242E", "#F4F6F9" },      // choice button
            { "#272C38", "#E6E9EF" },      // button, or a choice pointed at
            // lines
            { "#242833", "#CDD3DD" },      // window edge
            { "#262B36", "#DDE1E9" },      // under the title bar
            { "#232733", "#E6E9EF" },      // between groups of rows
            { "#2C313D", "#D5DAE3" },      // around menus, fields and choice buttons
            // text and icons
            { "#F2F4F8", "#171B24" }, { "#EEF1F6", "#171B24" }, { "#DDE1E8", "#171B24" },
            { "#C9CED8", "#333A48" },      // names in the compact view
            { "#AEB5C4", "#454E60" },      // quiet links
            { "#9AA2B3", "#626B7C" },      // grey values
            { "#8A93A6", "#5C6577" },      // title bar buttons
            { "#7D8699", "#5F687A" },      // notes
            { "#6B7385", "#5F687A" },      // PC name
            { "#4A5163", "#7B8496" },      // resize corner
            // statuses, as text
            { "#34D399", "#0A7049" }, { "#FACC15", "#8A5A00" }, { "#FB923C", "#B0440A" }, { "#F87171", "#C02222" }, { "#6B7280", "#858E9E" },
            { "#163626", "#DDF4E9" }, { "#3A3214", "#FBF0D2" }, { "#3A1A1C", "#FCE6E6" },      // behind them
            // controls
            { "#2BA97A", "#0F9D68" },      // switch that is on, edge of the picked choice
            { "#353B49", "#B4BBC8" },      // switch that is off
            { "#0C1F17", "#FFFFFF" },      // text on a green button
            { "#262B35", "#E1E5EC" },      // usage bar, or a title bar button pointed at
            { "#3A4150", "#BFC6D2" },      // scroll bar
            // network graph and usage bars
            { "#6E8BF5", "#4C68DC" }, { "#406E8BF5", "#404C68DC" }, { "#D58CF0", "#A447C4" },
            { "#12151B", "#F7F8FB" }, { "#232833", "#E4E8EF" }, { "#2E3440", "#D3D9E3" }
        };

        // Where one dark color needs two light ones, the second has a name.
        static readonly Dictionary<string, string[]> named = new Dictionary<string, string[]>
        {
            { "DotGreen", new[] { "#34D399", "#0F9D68" } }, { "DotYellow", new[] { "#FACC15", "#C48600" } }, { "DotOrange", new[] { "#FB923C", "#D9580D" } }, { "DotRed", new[] { "#F87171", "#D32F2F" } },
            { "Knob", new[] { "#AEB5C4", "#FFFFFF" } }, { "SwitchHover", new[] { "#20242E", "#E6E9EF" } }, { "RowEdge", new[] { "#181B22", "#E2E6ED" } }
        };

        public static bool IsLight { get; private set; }
        static ResourceDictionary current;

        public static bool Knows(string color) { return light.ContainsKey(color) || named.ContainsKey(color); }

        // The color to show for a dark value or a name.
        public static string Pick(string color)
        {
            string l; string[] pair;
            if (named.TryGetValue(color, out pair)) return pair[IsLight ? 1 : 0];
            return IsLight && light.TryGetValue(color, out l) ? l : color;
        }

        public static bool WantsLight(string theme, bool windowsIsLight) { return theme == Light || theme == Windows && windowsIsLight; }

        // Everything that is open changes at once. What was drawn from code is redrawn by MainWindow.Apply, which calls this first.
        public static void Use(string theme)
        {
            bool now = WantsLight(theme, theme == Windows && WindowsIsLight());
            if (current != null && now == IsLight) return;
            IsLight = now;
            var app = Application.Current;
            if (app == null) return;
            var next = new ResourceDictionary();
            foreach (var c in light.Keys) next[c] = Ui.Hex(c);
            foreach (var c in named.Keys) next[c] = Ui.Hex(c);
            var all = app.Resources.MergedDictionaries;
            if (current == null) all.Add(next); else all[all.IndexOf(current)] = next;
            current = next;
        }

        // Settings > Personalization > Colors > "Choose your default app mode". Windows itself takes a missing value as light.
        static bool WindowsIsLight()
        {
            try { return !Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1), 0); }
            catch { return false; }
        }
    }
}
