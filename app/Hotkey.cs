// One key combination that shows or hides the window from anywhere, also during a game.
// Windows is asked for that single combination (RegisterHotKey). The app never sees any other key press.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace PCMonitor
{
    public class Hotkey : IDisposable
    {
        public const string Default = "Ctrl + Alt + H";
        const int Id = 1, WM_HOTKEY = 0x0312, MOD_NOREPEAT = 0x4000;
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);

        readonly HwndSource window = new HwndSource(new HwndSourceParameters("Never60Hz hotkey") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });     // receives messages only
        bool on;
        public event Action Pressed;

        public Hotkey() { window.AddHook(Message); }

        // Returns false if another program already has the combination. An empty one switches the hotkey off.
        public bool Use(string text)
        {
            Release();
            ModifierKeys modifiers; Key key;
            if (!Parse(text, out modifiers, out key)) return string.IsNullOrEmpty(text);
            return on = RegisterHotKey(window.Handle, Id, (uint)modifiers | MOD_NOREPEAT, (uint)KeyInterop.VirtualKeyFromKey(key));
        }

        public void Release() { if (on) UnregisterHotKey(window.Handle, Id); on = false; }
        public void Dispose() { Release(); window.Dispose(); }

        IntPtr Message(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == WM_HOTKEY && Pressed != null) { handled = true; Pressed(); }
            return IntPtr.Zero;
        }

        // Two of Ctrl, Alt and Shift with a key, or one of them with a function key, so it can't take over typing or Ctrl+C.
        public static bool Allowed(ModifierKeys modifiers, Key key)
        {
            if (Name(key) == null || (modifiers & ModifierKeys.Windows) != 0) return false;
            int held = Names.Count(n => (modifiers & n.Value) != 0);
            bool function = key >= Key.F1 && key <= Key.F24;
            if (key == Key.F12 || key == Key.F4 && modifiers == ModifierKeys.Alt) return false;     // Windows keeps these
            return held >= 2 || held == 1 && function;
        }

        public static string Text(ModifierKeys modifiers, Key key)
        {
            return string.Join(" + ", Names.Where(n => (modifiers & n.Value) != 0).Select(n => n.Key).Concat(new[] { Name(key) }));
        }

        public static bool Parse(string text, out ModifierKeys modifiers, out Key key)
        {
            modifiers = ModifierKeys.None; key = Key.None;
            var parts = (text ?? "").Split('+').Select(p => p.Trim()).ToArray();
            foreach (var part in parts.Take(parts.Length - 1))
            {
                ModifierKeys m;
                if (!Names.TryGetValue(part, out m)) return false;
                modifiers |= m;
            }
            key = Keys().FirstOrDefault(k => string.Equals(Name(k), parts.Last(), StringComparison.OrdinalIgnoreCase));
            return key != Key.None && Allowed(modifiers, key);
        }

        static readonly Dictionary<string, ModifierKeys> Names = new Dictionary<string, ModifierKeys>(StringComparer.OrdinalIgnoreCase) { { "Ctrl", ModifierKeys.Control }, { "Alt", ModifierKeys.Alt }, { "Shift", ModifierKeys.Shift } };
        static IEnumerable<Key> Keys() { return Enum.GetValues(typeof(Key)).Cast<Key>().Where(k => Name(k) != null); }

        // null for keys that can't be used
        static string Name(Key k)
        {
            if (k >= Key.A && k <= Key.Z || k >= Key.F1 && k <= Key.F24) return k.ToString();
            if (k >= Key.D0 && k <= Key.D9) return k.ToString().Substring(1);
            if (k >= Key.NumPad0 && k <= Key.NumPad9) return "Num " + (k - Key.NumPad0);
            switch (k)
            {
                case Key.Space: return "Space"; case Key.Insert: return "Insert"; case Key.Home: return "Home"; case Key.End: return "End";
                case Key.PageUp: return "Page Up"; case Key.PageDown: return "Page Down";
                case Key.Left: return "Left"; case Key.Right: return "Right"; case Key.Up: return "Up"; case Key.Down: return "Down";
            }
            return null;
        }
    }
}
