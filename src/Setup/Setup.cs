// Revit Coordinates Kit - Setup.exe
// A one-file installer: the add-in for every Revit version is embedded. Installs per user (no admin rights):
//   %AppData%\RevitCoordinatesKit\<year>\RevitCoordinatesKit.dll
//   %AppData%\Autodesk\Revit\Addins\<year>\RevitCoordinatesKit.addin
//
// Without arguments it opens a window. For IT / scripts:
//   RevitCoordinatesKit-Setup.exe /install            versions of Revit found on the PC that aren't up to date
//   RevitCoordinatesKit-Setup.exe /install 2024 2025  those versions (always reinstalled)
//   RevitCoordinatesKit-Setup.exe /uninstall          all versions
// Exit codes: 0 OK, 1 error, 2 Revit is running, 3 no build for that version.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WD = System.Windows.Data;
using WI = System.Windows.Input;
using WM = System.Windows.Media;
using WMI = System.Windows.Media.Imaging;

namespace RevitCoordinatesKitSetup
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0) return Silent(args);
            SW.Application app = new SW.Application();
            app.Run(new SetupWindow());
            return 0;
        }

        static int Silent(string[] args)
        {
            try
            {
                bool remove = args.Any(a => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase) ||
                                            a.Equals("/remove", StringComparison.OrdinalIgnoreCase));
                Dictionary<string, string> payload = Kit.Payload();
                List<string> years = args.Where(a => Regex.IsMatch(a, @"^\d{4}$")).ToList();
                if (years.Count == 0)
                    years = remove ? payload.Keys.Where(Kit.IsInstalled).ToList()
                                   : payload.Keys.Where(y => (Kit.RevitInstalled(y) || Kit.IsInstalled(y)) && !Kit.UpToDate(y, payload[y])).ToList();
                if (Kit.RevitRunning()) return 2;
                foreach (string y in years)
                {
                    if (remove) { Kit.Remove(y); continue; }
                    if (!payload.ContainsKey(y)) return 3;
                    Kit.Install(y, payload[y]);
                }
                return 0;
            }
            catch (Exception) { return 1; }
        }
    }

    // Everything the installer does, without UI
    static class Kit
    {
        public const string Name = "Revit Coordinates Kit";
        public const string RepoUrl = "https://github.com/yasser-negm/RevitCoordinatesKit";
        const string AddInId = "B60A5266-8C61-41E8-AED9-FC7FE2B8A8BC";
        const string Dll = "RevitCoordinatesKit.dll";

        static readonly Assembly Asm = Assembly.GetExecutingAssembly();
        static List<string> uninstallNames;

        public static string Version { get { return Asm.GetName().Version.ToString(3); } }

        // When this Setup was built, e.g. "2026-12-13 10:40" (written by the build into build-stamp.txt)
        public static string Stamp
        {
            get
            {
                try
                {
                    using (Stream s = Asm.GetManifestResourceStream("build-stamp.txt"))
                        if (s != null) using (StreamReader r = new StreamReader(s)) return r.ReadToEnd().Trim();
                }
                catch (Exception) { }
                return "";
            }
        }

        // What this Setup installs, as shown in the list: "1.0.0 (2026-12-13 10:40)"
        public static string NewBuild { get { return Stamp.Length > 0 ? Version + " (" + Stamp + ")" : Version; } }
        static string AppData { get { return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); } }
        public static string AppFolder(string year) { return Path.Combine(AppData, "RevitCoordinatesKit", year); }
        public static string Manifest(string year) { return Path.Combine(AppData, "Autodesk", "Revit", "Addins", year, "RevitCoordinatesKit.addin"); }

        // Revit year -> embedded resource name
        public static Dictionary<string, string> Payload()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            foreach (string n in Asm.GetManifestResourceNames())
            {
                // e.g. RevitCoordinatesKitSetup.payload._2024.RevitCoordinatesKit.dll
                Match m = Regex.Match(n, @"payload[./\\]_?(\d{4})[./\\]RevitCoordinatesKit\.dll$", RegexOptions.IgnoreCase);
                if (m.Success) d[m.Groups[1].Value] = n;
            }
            return d;
        }

        public static bool RevitInstalled(string year)
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (File.Exists(Path.Combine(pf, "Autodesk", "Revit " + year, "Revit.exe"))) return true;
            if (uninstallNames == null) uninstallNames = ReadUninstallNames();
            Regex r = new Regex("^(Autodesk )?Revit " + year + @"(\.\d+)*$", RegexOptions.IgnoreCase);
            return uninstallNames.Any(n => r.IsMatch(n));
        }

        static List<string> ReadUninstallNames()
        {
            List<string> names = new List<string>();
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey un = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                {
                    if (un == null) return names;
                    foreach (string sub in un.GetSubKeyNames())
                        using (RegistryKey k = un.OpenSubKey(sub))
                        {
                            string dn = k == null ? null : k.GetValue("DisplayName") as string;
                            if (!string.IsNullOrEmpty(dn)) names.Add(dn.Trim());
                        }
                }
            }
            catch (Exception) { }
            return names;
        }

        // Installed for this Revit version: our manifest exists and points at our folder
        public static bool IsInstalled(string year)
        {
            try { return File.Exists(Manifest(year)) && File.ReadAllText(Manifest(year)).IndexOf(AppFolder(year), StringComparison.OrdinalIgnoreCase) >= 0; }
            catch (Exception) { return false; }
        }

        // Kit version (and build) installed for this Revit version ("" = not installed)
        public static string InstalledVersion(string year)
        {
            if (!IsInstalled(year)) return "";
            string v = Path.Combine(AppFolder(year), "version.txt");
            try { return File.Exists(v) ? File.ReadAllText(v).Trim() : "older build"; }
            catch (Exception) { return "older build"; }
        }

        // true when the installed DLL is byte for byte the one in this Setup
        public static bool UpToDate(string year, string resource)
        {
            if (!IsInstalled(year)) return false;
            string dll = Path.Combine(AppFolder(year), Dll);
            if (!File.Exists(dll)) return false;
            try
            {
                using (Stream a = Asm.GetManifestResourceStream(resource))
                using (FileStream b = File.OpenRead(dll))
                    return SameBytes(a, b);
            }
            catch (Exception) { return false; }
        }

        static bool SameBytes(Stream a, Stream b)
        {
            if (a.Length != b.Length) return false;
            byte[] x = new byte[65536], y = new byte[65536];
            while (true)
            {
                int n = a.Read(x, 0, x.Length);
                if (n == 0) return true;
                int m = 0;
                while (m < n) { int r = b.Read(y, m, n - m); if (r == 0) return false; m += r; }
                for (int i = 0; i < n; i++) if (x[i] != y[i]) return false;
            }
        }

        // Other manifests in that Revit version's Addins folder that load this add-in (e.g. a hand-made developer one)
        public static List<string> OtherManifests(string year)
        {
            List<string> list = new List<string>();
            string dir = Path.GetDirectoryName(Manifest(year));
            if (!Directory.Exists(dir)) return list;
            foreach (string f in Directory.GetFiles(dir, "*.addin"))
            {
                if (string.Equals(f, Manifest(year), StringComparison.OrdinalIgnoreCase)) continue;
                try { if (File.ReadAllText(f).IndexOf("RevitCoordinatesKit.App", StringComparison.Ordinal) >= 0) list.Add(f); }
                catch (Exception) { }
            }
            return list;
        }

        public static bool RevitRunning() { return Process.GetProcessesByName("Revit").Length > 0; }

        // Returns notes for the user (e.g. a renamed developer manifest)
        public static List<string> Install(string year, string resource)
        {
            List<string> notes = new List<string>();
            string folder = AppFolder(year);
            Directory.CreateDirectory(folder);
            try
            {
                using (Stream s = Asm.GetManifestResourceStream(resource))
                using (FileStream f = File.Create(Path.Combine(folder, Dll)))
                    s.CopyTo(f);
            }
            catch (IOException ex) { throw InUse(ex); }
            catch (UnauthorizedAccessException ex) { throw InUse(ex); }
            File.WriteAllText(Path.Combine(folder, "version.txt"), NewBuild);

            string xml =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                "<RevitAddIns>\r\n" +
                "  <AddIn Type=\"Application\">\r\n" +
                "    <Name>" + Name + "</Name>\r\n" +
                "    <Assembly>" + SecurityElement.Escape(Path.Combine(folder, Dll)) + "</Assembly>\r\n" +
                "    <FullClassName>RevitCoordinatesKit.App</FullClassName>\r\n" +
                "    <AddInId>" + AddInId + "</AddInId>\r\n" +
                "    <VendorId>RevitCoordinatesKit</VendorId>\r\n" +
                "    <VendorDescription>Revit Coordinates Kit - github.com/yasser-negm/RevitCoordinatesKit</VendorDescription>\r\n" +
                "  </AddIn>\r\n" +
                "</RevitAddIns>\r\n";
            Directory.CreateDirectory(Path.GetDirectoryName(Manifest(year)));
            File.WriteAllText(Manifest(year), xml, new UTF8Encoding(true));

            // Another manifest loading the same add-in would make Revit load it twice: rename it to .old, never delete
            foreach (string f in OtherManifests(year))
            {
                try
                {
                    string old = f + ".old";
                    if (File.Exists(old)) old = f + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".old";
                    File.Move(f, old);
                    notes.Add("Revit " + year + ": renamed " + Path.GetFileName(f) + " to " + Path.GetFileName(old) + " so Revit loads only one copy.");
                }
                catch (Exception) { }
            }
            return notes;
        }

        static Exception InUse(Exception ex)
        {
            return new Exception("the add-in file is in use. Close Revit completely (check Task Manager for a hidden Revit.exe), then try again. (" + ex.Message + ")");
        }

        public static void Remove(string year)
        {
            if (File.Exists(Manifest(year))) File.Delete(Manifest(year));
            try { if (Directory.Exists(AppFolder(year))) Directory.Delete(AppFolder(year), true); }
            catch (IOException ex) { throw InUse(ex); }
            catch (UnauthorizedAccessException ex) { throw InUse(ex); }
            string root = Path.Combine(AppData, "RevitCoordinatesKit");
            if (Directory.Exists(root) && !Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root);
        }
    }

    // ================= The window =================
    class SetupWindow : SW.Window
    {
        static readonly WM.Brush TextBrush = B(15, 23, 42), Muted = B(100, 116, 139), Line = B(226, 232, 240),
                                 CardBg = B(248, 250, 252), Accent = B(37, 99, 235), Green = B(21, 128, 61),
                                 ErrorText = B(185, 28, 28), Amber = B(180, 83, 9);

        readonly Dictionary<string, string> payload = Kit.Payload();
        readonly Dictionary<string, WC.CheckBox> boxes = new Dictionary<string, WC.CheckBox>();
        readonly Dictionary<string, WC.TextBlock> states = new Dictionary<string, WC.TextBlock>();
        readonly WC.TextBlock status = new WC.TextBlock();
        readonly WC.Button install, remove;

        static WM.SolidColorBrush B(byte r, byte g, byte b)
        {
            WM.SolidColorBrush x = new WM.SolidColorBrush(WM.Color.FromRgb(r, g, b));
            x.Freeze();
            return x;
        }

        public SetupWindow()
        {
            Title = Kit.Name + " " + Kit.Version + " - Setup";
            Width = 520;
            SizeToContent = SW.SizeToContent.Height;
            ResizeMode = SW.ResizeMode.NoResize;
            WindowStartupLocation = SW.WindowStartupLocation.CenterScreen;
            Background = WM.Brushes.White;
            FontFamily = new WM.FontFamily("Segoe UI");
            FontSize = 13;
            Foreground = TextBrush;
            UseLayoutRounding = true;
            WM.TextOptions.SetTextFormattingMode(this, WM.TextFormattingMode.Display);

            WC.StackPanel root = new WC.StackPanel { Margin = new SW.Thickness(24, 20, 24, 18) };

            // ---- Header ----
            WC.DockPanel head = new WC.DockPanel { Margin = new SW.Thickness(0, 0, 0, 16) };
            WC.Image logo = new WC.Image { Source = Logo(), Width = 48, Height = 48, Margin = new SW.Thickness(0, 0, 14, 0) };
            WC.DockPanel.SetDock(logo, WC.Dock.Left);
            head.Children.Add(logo);
            WC.StackPanel ht = new WC.StackPanel { VerticalAlignment = SW.VerticalAlignment.Center };
            ht.Children.Add(new WC.TextBlock { Text = Kit.Name, FontSize = 20, FontWeight = SW.FontWeights.SemiBold });
            ht.Children.Add(new WC.TextBlock { Text = "Version " + Kit.Version + (Kit.Stamp.Length > 0 ? "   ·   built " + Kit.Stamp : "") + "   ·   Set Datum and Coordinates Report", Foreground = Muted, TextWrapping = SW.TextWrapping.Wrap });
            head.Children.Add(ht);
            root.Children.Add(head);

            root.Children.Add(new WC.TextBlock
            {
                Text = "Only the Revit versions that need installing or updating are ticked. Tick any other version to reinstall it.",
                Margin = new SW.Thickness(0, 0, 0, 10), TextWrapping = SW.TextWrapping.Wrap
            });

            // ---- One line per Revit version ----
            WC.Border list = new WC.Border
            {
                Background = CardBg, BorderBrush = Line, BorderThickness = new SW.Thickness(1),
                CornerRadius = new SW.CornerRadius(8), Padding = new SW.Thickness(14, 6, 14, 6)
            };
            WC.StackPanel rows = new WC.StackPanel();
            foreach (string y in payload.Keys.OrderBy(k => k))
            {
                WC.DockPanel row = new WC.DockPanel { Margin = new SW.Thickness(0, 6, 0, 6) };
                WC.TextBlock st = new WC.TextBlock { VerticalAlignment = SW.VerticalAlignment.Center, Foreground = Muted, TextAlignment = SW.TextAlignment.Right, MinWidth = 190, TextWrapping = SW.TextWrapping.Wrap };
                WC.DockPanel.SetDock(st, WC.Dock.Right);
                row.Children.Add(st);
                WC.CheckBox cb = new WC.CheckBox
                {
                    Content = "Revit " + y, FontWeight = SW.FontWeights.SemiBold,
                    VerticalContentAlignment = SW.VerticalAlignment.Center, Cursor = WI.Cursors.Hand
                };
                cb.Checked += delegate { UpdateButtons(); };
                cb.Unchecked += delegate { UpdateButtons(); };
                row.Children.Add(cb);
                rows.Children.Add(row);
                boxes[y] = cb;
                states[y] = st;
            }
            if (payload.Count == 0)
                rows.Children.Add(new WC.TextBlock { Text = "This Setup contains no add-in files. Build it with build.ps1.", Foreground = ErrorText, Margin = new SW.Thickness(0, 6, 0, 6) });
            list.Child = rows;
            root.Children.Add(list);

            status.Margin = new SW.Thickness(0, 12, 0, 0);
            status.TextWrapping = SW.TextWrapping.Wrap;
            status.Foreground = Muted;
            status.MinHeight = 36;
            root.Children.Add(status);

            // ---- Buttons ----
            WC.DockPanel foot = new WC.DockPanel { Margin = new SW.Thickness(0, 10, 0, 0) };
            WC.StackPanel right = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
            WC.DockPanel.SetDock(right, WC.Dock.Right);
            WC.Button close = MakeButton("Close", false);
            close.IsCancel = true;
            close.Click += delegate { Close(); };
            install = MakeButton("Install", true);
            install.IsDefault = true;
            install.Margin = new SW.Thickness(8, 0, 0, 0);
            install.Click += delegate { Run(false); };
            right.Children.Add(close);
            right.Children.Add(install);
            foot.Children.Add(right);
            remove = MakeButton("Remove", false);
            remove.HorizontalAlignment = SW.HorizontalAlignment.Left;
            remove.Click += delegate { Run(true); };
            foot.Children.Add(remove);
            root.Children.Add(foot);

            // ---- Link ----
            WC.TextBlock link = new WC.TextBlock { Margin = new SW.Thickness(0, 14, 0, 0), FontSize = 12 };
            SW.Documents.Hyperlink h = new SW.Documents.Hyperlink(new SW.Documents.Run("github.com/yasser-negm/RevitCoordinatesKit"));
            h.Foreground = Accent;
            h.Click += delegate { try { Process.Start(Kit.RepoUrl); } catch (Exception) { } };
            link.Inlines.Add(new SW.Documents.Run("Free and open source (MIT).  ") { Foreground = Muted });
            link.Inlines.Add(h);
            root.Children.Add(link);

            Content = root;

            Refresh(true);
            ShowSummary();
        }

        // What needs doing, in one line under the list
        void ShowSummary()
        {
            if (payload.Count == 0) { status.Text = ""; return; }
            List<string> updates = payload.Keys.Where(y => Kit.IsInstalled(y) && !Kit.UpToDate(y, payload[y])).OrderBy(y => y).ToList();
            List<string> dev = payload.Keys.Where(y => !Kit.IsInstalled(y) && Kit.OtherManifests(y).Count > 0).OrderBy(y => y).ToList();
            List<string> fresh = payload.Keys.Where(y => !Kit.IsInstalled(y) && !dev.Contains(y) && Kit.RevitInstalled(y)).OrderBy(y => y).ToList();
            updates.AddRange(dev);
            List<string> parts = new List<string>();
            if (updates.Count > 0) parts.Add((updates.Count == 1 ? "1 update" : updates.Count + " updates") + " ready: Revit " + string.Join(", ", updates) + ".");
            if (fresh.Count > 0) parts.Add("Not installed yet: Revit " + string.Join(", ", fresh) + ".");
            if (parts.Count == 0)
            {
                status.Foreground = Green;
                status.Text = payload.Keys.Any(Kit.IsInstalled) ? "Everything is up to date. Nothing to install." : "No Revit version found on this PC. Tick a version to install it anyway.";
                return;
            }
            status.Foreground = TextBrush;
            status.Text = string.Join(" ", parts) + " Close Revit first. No admin rights needed.";
        }

        void Refresh(bool setTicks)
        {
            foreach (string y in boxes.Keys)
            {
                bool revit = Kit.RevitInstalled(y);
                bool installed = Kit.IsInstalled(y);
                bool current = installed && Kit.UpToDate(y, payload[y]);
                bool devBuild = !installed && Kit.OtherManifests(y).Count > 0;
                string head, sub;
                WM.Brush color;
                bool tick;
                if (current) { head = "\u2713 Up to date"; sub = Kit.InstalledVersion(y); color = Green; tick = false; }
                else if (installed) { head = "Update ready"; sub = Kit.InstalledVersion(y) + "  \u2192  " + Kit.NewBuild; color = Amber; tick = true; }
                else if (devBuild) { head = "Update ready"; sub = "replaces a developer build"; color = Amber; tick = true; }
                else if (revit) { head = "Not installed"; sub = "Revit " + y + " found"; color = TextBrush; tick = true; }
                else { head = "Not installed"; sub = "Revit " + y + " not found"; color = Muted; tick = false; }

                WC.TextBlock st = states[y];
                st.Inlines.Clear();
                st.Inlines.Add(new SW.Documents.Run(head) { FontWeight = SW.FontWeights.SemiBold, Foreground = color });
                st.Inlines.Add(new SW.Documents.LineBreak());
                st.Inlines.Add(new SW.Documents.Run(sub) { Foreground = Muted, FontSize = 12 });
                if (setTicks) boxes[y].IsChecked = tick;
            }
            UpdateButtons();
        }

        void UpdateButtons()
        {
            List<string> ticked = boxes.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
            install.IsEnabled = ticked.Count > 0;
            install.Content = ticked.Count == 0 ? "Install"
                            : ticked.All(Kit.IsInstalled) ? "Update (" + ticked.Count + ")"
                            : "Install (" + ticked.Count + ")";
            remove.IsEnabled = ticked.Any(Kit.IsInstalled);
        }

        void Run(bool removing)
        {
            List<string> years = boxes.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).OrderBy(y => y).ToList();
            if (years.Count == 0) return;
            if (Kit.RevitRunning())
            {
                SW.MessageBox.Show(this, "Revit is running. Close it first, then try again.\n\nIf it already looks closed, check Task Manager for a hidden Revit.exe.",
                    Kit.Name, SW.MessageBoxButton.OK, SW.MessageBoxImage.Warning);
                return;
            }

            if (removing) years = years.Where(Kit.IsInstalled).ToList();
            List<string> errors = new List<string>(), notes = new List<string>(), done = new List<string>();
            foreach (string y in years)
            {
                try
                {
                    if (removing) Kit.Remove(y);
                    else notes.AddRange(Kit.Install(y, payload[y]));
                    done.Add(y);
                }
                catch (Exception ex) { errors.Add("Revit " + y + ": " + ex.Message); }
            }
            Refresh(true);

            if (errors.Count > 0)
            {
                status.Foreground = ErrorText;
                status.Text = (done.Count > 0 ? (removing ? "Removed from Revit " : "Installed for Revit ") + string.Join(", ", done) + ".\n" : "") +
                              "Failed:\n" + string.Join("\n", errors);
                return;
            }
            status.Foreground = Green;
            status.Text = removing
                ? "Removed from Revit " + string.Join(", ", done) + "."
                : "Installed for Revit " + string.Join(", ", done) + ". Start Revit and choose \"Always Load\". " +
                  "The buttons are on the Manage tab, next to Project Location." + (notes.Count > 0 ? "\n" + string.Join("\n", notes) : "");
        }

        static WMI.BitmapSource Logo()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Setup.png"))
                {
                    if (s == null) return null;
                    WMI.BitmapFrame f = WMI.BitmapFrame.Create(s, WMI.BitmapCreateOptions.PreservePixelFormat, WMI.BitmapCacheOption.OnLoad);
                    f.Freeze();
                    return f;
                }
            }
            catch (Exception) { return null; }
        }

        static WC.Button MakeButton(string text, bool primary)
        {
            SW.FrameworkElementFactory bd = new SW.FrameworkElementFactory(typeof(WC.Border));
            bd.SetValue(WC.Border.CornerRadiusProperty, new SW.CornerRadius(6));
            bd.SetBinding(WC.Border.BackgroundProperty, new WD.Binding("Background") { RelativeSource = WD.RelativeSource.TemplatedParent });
            bd.SetBinding(WC.Border.BorderBrushProperty, new WD.Binding("BorderBrush") { RelativeSource = WD.RelativeSource.TemplatedParent });
            bd.SetBinding(WC.Border.BorderThicknessProperty, new WD.Binding("BorderThickness") { RelativeSource = WD.RelativeSource.TemplatedParent });
            SW.FrameworkElementFactory cp = new SW.FrameworkElementFactory(typeof(WC.ContentPresenter));
            cp.SetValue(SW.FrameworkElement.HorizontalAlignmentProperty, SW.HorizontalAlignment.Center);
            cp.SetValue(SW.FrameworkElement.VerticalAlignmentProperty, SW.VerticalAlignment.Center);
            bd.AppendChild(cp);
            WC.ControlTemplate t = new WC.ControlTemplate(typeof(WC.Button)) { VisualTree = bd };
            SW.Trigger hover = new SW.Trigger { Property = SW.UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new SW.Setter(SW.UIElement.OpacityProperty, 0.88));
            SW.Trigger off = new SW.Trigger { Property = SW.UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new SW.Setter(SW.UIElement.OpacityProperty, 0.45));
            t.Triggers.Add(hover);
            t.Triggers.Add(off);

            return new WC.Button
            {
                Content = text, MinWidth = 100, Height = 34, Padding = new SW.Thickness(16, 0, 16, 0),
                FontWeight = SW.FontWeights.SemiBold, Cursor = WI.Cursors.Hand, BorderThickness = new SW.Thickness(1),
                Foreground = primary ? WM.Brushes.White : TextBrush,
                Background = primary ? Accent : WM.Brushes.White,
                BorderBrush = primary ? Accent : Line,
                Template = t
            };
        }
    }
}
