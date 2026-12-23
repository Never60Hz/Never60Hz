// Shared look: colors, small menus, and the window that every dialog uses.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace PCMonitor
{
    public static class Ui
    {
        static readonly Dictionary<string, Brush> cache = new Dictionary<string, Brush>();
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI");

        // Takes the dark color and gives the one for the theme in use. See Palette.cs.
        public static Brush Hex(string hex)
        {
            Brush b;
            hex = Palette.Pick(hex);
            if (!cache.TryGetValue(hex, out b)) { b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); cache[hex] = b; }
            return b;
        }

        // The colors of Status for small dots, which can be brighter than text on white.
        public static Brush Dot(string color)
        {
            return Hex(color == "green" ? "DotGreen" : color == "yellow" ? "DotYellow" : color == "orange" ? "DotOrange" : color == "red" ? "DotRed" : "#6B7280");
        }

        // Like setting it to Hex, but it also follows when the theme changes while it is on screen.
        public static void Paint(FrameworkElement e, DependencyProperty what, string hex)
        {
            if (Palette.Knows(hex)) e.SetResourceReference(what, hex); else e.SetValue(what, Hex(hex));
        }

        public static double Shadow(double dark) { return Palette.IsLight ? dark * 0.55 : dark; }

        public static Brush Status(string color)
        {
            return Hex(color == "green" ? "#34D399" : color == "yellow" ? "#FACC15" : color == "orange" ? "#FB923C" : color == "red" ? "#F87171" : "#6B7280");
        }

        // The light next to each row is more vivid than the same color in text. White: for light mode.
        public static Brush Light(string color, bool white)
        {
            if (white) return Hex(color == "green" ? "#00B56A" : color == "yellow" ? "#EBA400" : color == "orange" ? "#FA6400" : color == "red" ? "#EB1F2D" : "#858E9E");
            return Hex(color == "green" ? "#14EC92" : color == "yellow" ? "#FFD60A" : color == "orange" ? "#FF8A1C" : color == "red" ? "#FF4F55" : "#7B8393");
        }

        // How strong the ring around that light is.
        public static double LightRing(bool white) { return white ? 0.32 : 0.42; }

        public static string Text(string resource)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
        }

        public static T Load<T>(string resource) where T : class { return (T)XamlReader.Parse(Themed(Text(resource))); }

        // The colors in the XAML files follow the theme too.
        static string Themed(string xaml)
        {
            return Regex.Replace(xaml, "\"(#[0-9A-F]{6,8})\"", m => Palette.Knows(m.Groups[1].Value) ? "\"{DynamicResource " + m.Groups[1].Value + "}\"" : m.Value);
        }

        // The picture is never stretched: the nearest of the sizes in app.ico is shown pixel for pixel at this screen scaling and zoom.
        public static void SizeLogo(StackPanel logo, double size, double zoom)
        {
            TextElement.SetFontSize(logo, size);
            var mark = (Image)logo.FindName("Mark");
            Action fit = () =>
            {
                var source = PresentationSource.FromVisual(logo);
                double scale = zoom * (source == null ? 1 : source.CompositionTarget.TransformToDevice.M11), wanted = size * 1.25 * scale;
                var frame = Icon.Decoder.Frames.OrderBy(f => Math.Abs(f.PixelWidth - wanted)).First();
                mark.Source = frame; mark.Width = mark.Height = frame.PixelWidth / scale;
            };
            fit();
            if (!logo.IsLoaded) logo.Loaded += (s, e) => fit();
        }

        public static object Res(string key) { return Application.Current.FindResource(key); }

        static BitmapFrame icon;
        public static BitmapFrame Icon
        {
            get
            {
                if (icon == null) icon = BitmapFrame.Create(Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                return icon;
            }
        }

        public static TextBlock Label(string text, double size = 12.5, string color = "#DDE1E8")
        {
            var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
            Paint(t, TextBlock.ForegroundProperty, color);
            return t;
        }

        public static TextBlock Heading(string text) { var t = Label(text, 11.5, "#7D8699"); t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(0, 14, 0, 7); return t; }
        public static TextBlock Hint(string text) { var t = Label(text, 11.5, "#7D8699"); t.Margin = new Thickness(0, 4, 0, 0); return t; }

        public static TextBlock Link(string text, string color, Action click)
        {
            var t = Label(text, 11, color);
            t.Cursor = Cursors.Hand; t.Background = Brushes.Transparent; t.TextWrapping = TextWrapping.NoWrap;
            t.MouseEnter += (s, e) => t.TextDecorations = TextDecorations.Underline;
            t.MouseLeave += (s, e) => t.TextDecorations = null;
            t.MouseLeftButtonDown += (s, e) => e.Handled = true;
            t.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return t;
        }

        public static Button Button(string text, string style, Action click)
        {
            var b = new Button { Content = text, Style = (Style)Res(style) };
            b.Click += (s, e) => click();
            return b;
        }

        // A name, a quieter note under it, and a switch.
        public static CheckBox Toggle(string text, string note, bool on, Action<bool> changed)
        {
            object content = text;
            if (note != null)
            {
                var p = new StackPanel();
                var name = Label(text); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
                p.Children.Add(name); p.Children.Add(Label(note, 11, "#7D8699"));
                content = p;
            }
            var c = new CheckBox { Content = content, IsChecked = on, Style = (Style)Res("Toggle") };
            c.Click += (s, e) => changed(c.IsChecked == true);
            return c;
        }

        public static TextBox Field(string text, double width)
        {
            var f = new TextBox { Text = text, Width = width, Style = (Style)Res("Field"), HorizontalAlignment = HorizontalAlignment.Left };
            f.GotKeyboardFocus += (s, e) => f.SelectAll();
            return f;
        }

        public static WrapPanel Chips<T>(IEnumerable<T> values, Func<T, string> text, T selected, Action<T> pick)
        {
            var p = new WrapPanel();
            string group = Guid.NewGuid().ToString();
            foreach (var v in values)
            {
                T value = v;
                var r = new RadioButton { Content = text(v), GroupName = group, IsChecked = Equals(v, selected), Style = (Style)Res("Chip") };
                r.Checked += (s, e) => pick(value);
                p.Children.Add(r);
            }
            return p;
        }

        // ---------------------------------------------------------------- small pop-up panel

        public static Popup Panel(UIElement content, UIElement target, PlacementMode place, double scale)
        {
            var card = new Border
            {
                Background = Hex("#1A1E27"), BorderBrush = Hex("#2C313D"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(4), Margin = new Thickness(6, 4, 10, 10),
                Child = content, LayoutTransform = new ScaleTransform(scale, scale), Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = Shadow(0.5) }
            };
            TextElement.SetFontFamily(card, Font);
            TextOptions.SetTextFormattingMode(card, TextFormattingMode.Display);
            var p = new Popup { StaysOpen = false, AllowsTransparency = true, Placement = place, PlacementTarget = target, Child = card };
            card.KeyDown += (s, e) => { if (e.Key == Key.Escape) p.IsOpen = false; };
            return p;
        }

        public class Item
        {
            public string Text; public Action Do; public bool Ticked, Separator, Title;
            public static Item Line() { return new Item { Separator = true }; }
        }

        public static Popup Menu(IEnumerable<Item> items, UIElement target, PlacementMode place, double scale)
        {
            var list = new StackPanel { MinWidth = 130 };
            var popup = Panel(list, target, place, scale);
            foreach (var i in items)
            {
                var item = i;
                if (i.Separator) { list.Children.Add(new Border { Height = 1, Background = Hex("#2C313D"), Margin = new Thickness(8, 4, 8, 4) }); continue; }
                if (i.Title) { var t = Label(i.Text, 11, "#7D8699"); t.Margin = new Thickness(10, 6, 12, 4); t.MaxWidth = 240; list.Children.Add(t); continue; }
                var b = Button(i.Text, "MenuBtn", () => { popup.IsOpen = false; item.Do(); });
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                if (i.Ticked) b.Foreground = Status("green");
                list.Children.Add(b);
            }
            popup.IsOpen = true;
            return popup;
        }

        // A slow, soft pulse. Ten frames a second is plenty and keeps it off the processor.
        public static void Pulse(UIElement e, bool on)
        {
            if (!on) { e.BeginAnimation(UIElement.OpacityProperty, null); return; }
            var a = new DoubleAnimation(1, 0.25, TimeSpan.FromSeconds(1.1)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            Timeline.SetDesiredFrameRate(a, 10);
            e.BeginAnimation(UIElement.OpacityProperty, a);
        }
    }

    // A small window with a title bar, in the same style as the main one.
    public class DarkWindow : Window
    {
        protected readonly StackPanel Body = new StackPanel { Margin = new Thickness(18, 6, 18, 18) };
        protected readonly StackPanel Foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(18, 0, 18, 18) };

        public DarkWindow(Window owner, string title, double width)
        {
            Owner = owner; Title = title; Icon = Ui.Icon; FontFamily = Ui.Font;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight; ShowInTaskbar = false; UseLayoutRounding = true; Topmost = owner.Topmost;
            WindowStartupLocation = WindowStartupLocation.Manual;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            var close = Ui.Button(null, "IconBtn", Close); close.Content = Ui.Res("IconClose"); close.HorizontalAlignment = HorizontalAlignment.Right;
            var name = Ui.Label(title, 14, "#F2F4F8"); name.FontWeight = FontWeights.SemiBold; name.VerticalAlignment = VerticalAlignment.Center; name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis; name.Margin = new Thickness(0, 0, 34, 0);
            var bar = new Border { CornerRadius = new CornerRadius(13, 13, 0, 0), Padding = new Thickness(18, 7, 8, 7), BorderThickness = new Thickness(0, 0, 0, 1), Cursor = Cursors.SizeAll, Child = new Grid { Children = { name, close } } };
            Ui.Paint(bar, Border.BackgroundProperty, "#1A1E27"); Ui.Paint(bar, Border.BorderBrushProperty, "#262B36");
            bar.MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };
            var card = new Border
            {
                Width = width, Margin = new Thickness(14), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 3, Opacity = Ui.Shadow(0.55) }, Child = new StackPanel { Children = { bar, Body, Foot } }
            };
            Ui.Paint(card, Border.BackgroundProperty, "#111318"); Ui.Paint(card, Border.BorderBrushProperty, "#2C313D");
            Content = card;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Loaded += (s, e) => PlaceNextTo(owner);
        }

        void PlaceNextTo(Window o)
        {
            var area = Screens.WorkArea(o);
            double left = o.Left + (o.ActualWidth - ActualWidth) / 2, top = o.Top + 50;
            Left = Math.Max(area.Left, Math.Min(left, area.Right - ActualWidth));
            Top = Math.Max(area.Top, Math.Min(top, area.Bottom - ActualHeight));
        }

        protected void Buttons(string ok, Action save)
        {
            var cancel = Ui.Button("Cancel", "Secondary", Close); cancel.Margin = new Thickness(0, 0, 8, 0);
            var yes = Ui.Button(ok, "Primary", save); yes.IsDefault = true;
            Foot.Children.Add(cancel); Foot.Children.Add(yes);
        }
    }
}
