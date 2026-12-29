// Revit Coordinates Kit - Set Datum: gives a model a map coordinate system (e.g. UTM84-37N), or changes the one it has.
//
// Two ways:
//  - Pick a WGS 84 / UTM zone. Latitude/longitude are calculated from the model's own shared coordinates
//    (Revit's site latitude/longitude is the position of the internal origin).
//  - Copy from a linked or open model: its exact coordinate system definition and its latitude/longitude/time zone.
//
// Changing an existing one uses only Revit's own SetGeoCoordinateSystem. ResetSharedCoordinates is never used:
// it destroys the shared-coordinates relationship with linked models (only Acquire/Publish Coordinates create it).
//
// Nothing moves: named locations, survey point, project base point and levels are recorded first and verified
// afterwards; if anything differs the transaction is rolled back.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WI = System.Windows.Input;
using WM = System.Windows.Media;

namespace RevitCoordinatesKit
{
    [Transaction(TransactionMode.Manual)]
    public class SetDatumCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uidoc = data.Application.ActiveUIDocument;
                if (uidoc == null) { TaskDialog.Show("Set Datum", "Open a model first."); return Result.Cancelled; }
                return SetDatum.Run(data.Application, uidoc.Document);
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Set Datum", "Something went wrong:\n\n" + ex.Message);
                return Result.Failed;
            }
        }
    }

    // A model the datum can be copied from
    class DatumSource
    {
        public string Label { get; set; }
        public string CrsId, CrsDefinition;
        public double Lat, Lon, Tz;
        public SiteLocation Site;
        public override string ToString() { return Label; }
    }

    // What the user chose in the window
    class DatumChoice
    {
        public bool FromZone;
        public string ZoneKey;           // e.g. UTM84-37N
        public int Zone; public bool North;
        public DatumSource Source;
        public bool SetSite;
        public double Lat, Lon, Tz;      // radians / hours, used when SetSite
    }

    static class SetDatum
    {
        const string DatumTitle = "Set Datum";   // Revit puts the add-in name in front

        public static Result Run(UIApplication uiapp, Document doc)
        {
            if (doc.IsFamilyDocument) { TaskDialog.Show(DatumTitle, "This works on project models, not families."); return Result.Cancelled; }

            Snapshot before = Geo.Take(doc);
            bool changing = !string.IsNullOrEmpty(before.Crs);

            ProjectPosition origin = doc.ActiveProjectLocation.GetProjectPosition(XYZ.Zero);
            double originE = origin.EastWest * Geo.FtToM, originN = origin.NorthSouth * Geo.FtToM;

            // ---- Ask ----
            List<DatumSource> sources = FindSources(uiapp, doc);
            DatumWindow w = new DatumWindow(uiapp.MainWindowHandle, doc.Title, before.Crs, before.ActiveLocation, originE, originN, before.Lat, before.Lon, before.Tz, sources);
            if (w.ShowDialog() != true || w.Choice == null) return Result.Cancelled;
            DatumChoice choice = w.Choice;
            string target = choice.FromZone ? choice.ZoneKey : choice.Source.CrsId;

            if (changing && string.Equals(before.Crs, target, StringComparison.OrdinalIgnoreCase))
            {
                TaskDialog.Show(DatumTitle, "This model already uses " + before.Crs + ". Nothing changed.");
                return Result.Cancelled;
            }

            // ---- Confirm a change of an existing datum ----
            if (changing)
            {
                TaskDialog ask = new TaskDialog(DatumTitle);
                ask.MainInstruction = "Change the datum from " + before.Crs + " to " + target + "?";
                ask.MainContent = "Nothing in the model moves: named locations, survey point, project base point and levels are checked " +
                                  "afterwards, and any difference rolls the whole change back.\n\n" +
                                  "Only Revit's own change is used. If Revit refuses it, nothing is changed " +
                                  "(shared coordinates are never reset, so links keep their shared relationship).";
                ask.FooterText = "Do this on a detached / handover copy first. Undo with Ctrl+Z.";
                ask.CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No;
                ask.DefaultButton = TaskDialogResult.No;
                if (ask.Show() != TaskDialogResult.Yes) return Result.Cancelled;
            }

            // ---- Sanity checks (zone mode) ----
            if (choice.FromZone)
            {
                List<string> warn = new List<string>();
                if (originE < 100000 || originE > 900000 || originN < 0 || originN > 9400000)
                    warn.Add("The model's shared coordinates (E " + originE.ToString("0.000", CultureInfo.InvariantCulture) + ", N " + originN.ToString("0.000", CultureInfo.InvariantCulture) +
                             ") don't look like UTM metres. The model may use a local grid; a UTM datum would then place it wrongly.");
                if (!Geo.IsRevitDefaultSite(before.Lat, before.Lon) && choice.SetSite &&
                    (Math.Abs(before.Lat - choice.Lat) > 0.01 * Math.PI / 180 || Math.Abs(before.Lon - choice.Lon) > 0.01 * Math.PI / 180))
                    warn.Add("The model's current latitude/longitude (" + Geo.Deg(before.Lat) + ", " + Geo.Deg(before.Lon) +
                             ") is far from what " + choice.ZoneKey + " gives (" + Geo.Deg(choice.Lat) + ", " + Geo.Deg(choice.Lon) + "). Check the zone.");
                if (warn.Count > 0)
                {
                    TaskDialog td = new TaskDialog(DatumTitle);
                    td.MainInstruction = "Check before continuing";
                    td.MainContent = string.Join("\n\n", warn);
                    td.CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No;
                    td.DefaultButton = TaskDialogResult.No;
                    td.FooterText = "Yes = continue anyway";
                    if (td.Show() != TaskDialogResult.Yes) return Result.Cancelled;
                }
            }

            // ---- Worksharing ----
            if (doc.IsWorkshared)
            {
                string owners = Geo.Borrow(doc);
                if (owners != null)
                {
                    TaskDialog.Show(DatumTitle, "Can't edit the coordinate elements; they are owned by other users:\n\n" + owners +
                                                "\nAsk them to sync/relinquish, then run again.");
                    return Result.Cancelled;
                }
            }

            // ---- Change ----
            string definition = choice.FromZone ? choice.ZoneKey : choice.Source.CrsDefinition;
            List<string> diffs;
            Snapshot after;
            bool compatible = false;
            using (Transaction t = new Transaction(doc, "Set datum " + target))
            {
                t.Start();
                try
                {
                    doc.SiteLocation.SetGeoCoordinateSystem(definition);

                    SiteLocation site = doc.SiteLocation;
                    if (choice.SetSite)
                    {
                        site.Latitude = choice.Lat;
                        site.Longitude = choice.Lon;
                        site.TimeZone = choice.Tz;
                    }
                    doc.Regenerate();
                }
                catch (Exception ex)
                {
                    t.RollBack();
                    TaskDialog.Show(DatumTitle, "Revit refused the coordinate system '" + target + "'. Nothing changed.\n\n" + ex.Message);
                    return Result.Failed;
                }

                after = Geo.Take(doc);
                diffs = Geo.Compare(before, after, false);

                if (string.IsNullOrEmpty(after.Crs)) diffs.Insert(0, "No coordinate system was assigned.");
                else if (!string.Equals(after.Crs, target, StringComparison.OrdinalIgnoreCase))
                    diffs.Insert(0, "Coordinate system is " + after.Crs + ", expected " + target + ".");
                if (choice.SetSite && (Math.Abs(after.Lat - choice.Lat) > Geo.Tol || Math.Abs(after.Lon - choice.Lon) > Geo.Tol || Math.Abs(after.Tz - choice.Tz) > Geo.Tol))
                    diffs.Add("Latitude/longitude/time zone did not take the new values.");
                if (!choice.FromZone)
                {
                    compatible = doc.SiteLocation.IsCompatibleWith(choice.Source.Site);
                    if (choice.SetSite && !compatible) diffs.Add("Revit still reports the model as not compatible with " + choice.Source.Label + ".");
                }

                if (diffs.Count > 0)
                {
                    t.RollBack();
                    TaskDialog.Show(DatumTitle, "Rolled back, nothing changed:\n\n" + string.Join("\n", diffs.Take(30)));
                    return Result.Failed;
                }
                t.Commit();
            }

            // ---- Report ----
            StringBuilder r = new StringBuilder();
            r.AppendLine("Coordinate system: " + (changing ? before.Crs : "(none)") + "  ->  " + after.Crs);
            r.AppendLine("Latitude / longitude: " + Geo.Deg(before.Lat) + ", " + Geo.Deg(before.Lon) + "  ->  " + Geo.Deg(after.Lat) + ", " + Geo.Deg(after.Lon) +
                         (choice.SetSite ? "" : "  (not set by you)"));
            r.AppendLine("Time zone: UTC" + Geo.TzText(before.Tz) + "  ->  UTC" + Geo.TzText(after.Tz));
            if (!choice.FromZone) r.AppendLine("Compatible with " + choice.Source.Label + ": " + (compatible ? "yes" : "NO"));
            r.AppendLine();
            r.AppendLine("Verified unchanged: " + after.Locations.Count + " named locations, survey point, project base point, " + after.Levels.Count + " levels.");

            TaskDialog done = new TaskDialog(DatumTitle);
            done.MainInstruction = (changing ? "Datum changed: " : "Datum set: ") + after.Crs;
            done.MainContent = r.ToString();
            done.FooterText = "One undo step; nothing saved or synced. Links come in by shared coordinates once the other model has the same " +
                              "coordinate system. Run Coordinates Report to check.";
            done.Show();
            return Result.Succeeded;
        }


        static List<DatumSource> FindSources(UIApplication uiapp, Document doc)
        {
            List<DatumSource> list = new List<DatumSource>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<Document, string> add = (d, kind) =>
            {
                if (d == null || d.IsFamilyDocument || d.Equals(doc)) return;
                SiteLocation s = d.SiteLocation;
                if (string.IsNullOrEmpty(s.GeoCoordinateSystemId)) return;
                if (!seen.Add(d.Title)) return;
                list.Add(new DatumSource
                {
                    Label = d.Title + "   (" + s.GeoCoordinateSystemId + ", " + kind + ")",
                    CrsId = s.GeoCoordinateSystemId,
                    CrsDefinition = s.GeoCoordinateSystemDefinition,
                    Lat = s.Latitude, Lon = s.Longitude, Tz = s.TimeZone,
                    Site = s
                });
            };
            foreach (RevitLinkInstance li in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)))
                add(li.GetLinkDocument(), "link");
            foreach (Document d in uiapp.Application.Documents)
                if (!d.IsLinked) add(d, "open");
            return list.OrderBy(s => s.Label).ToList();
        }

    }

    // ================= The window =================
    class DatumWindow : SW.Window
    {
        public DatumChoice Choice;

        readonly double originE, originN;
        readonly List<DatumSource> sources;

        readonly WC.RadioButton rbZone = new WC.RadioButton(), rbCopy = new WC.RadioButton();
        readonly WC.ComboBox cbZone = new WC.ComboBox(), cbSrc = new WC.ComboBox(), cbTz = new WC.ComboBox();
        readonly WC.CheckBox chkSite = new WC.CheckBox();
        readonly WC.TextBlock zoneMsg = new WC.TextBlock(), srcMsg = new WC.TextBlock(), tzMsg = new WC.TextBlock();
        readonly WC.TextBlock preview = new WC.TextBlock();
        readonly WC.TextBlock tzLabel = new WC.TextBlock();
        WC.Button okButton;

        static readonly WM.Brush TextMuted = Ui.MutedBrush;
        static readonly WM.Brush ErrorText = Ui.ErrorText;

        public DatumWindow(IntPtr owner, string model, string currentCrs, string activeLoc, double originE, double originN,
                           double lat, double lon, double tz, List<DatumSource> sources)
        {
            this.originE = originE; this.originN = originN; this.sources = sources;
            bool defaultSite = Geo.IsRevitDefaultSite(lat, lon);

            Ui.Setup(this, "Set Datum - Revit Coordinates Kit", owner);
            Width = 600;
            SizeToContent = SW.SizeToContent.Height;
            ResizeMode = SW.ResizeMode.NoResize;

            WC.StackPanel root = new WC.StackPanel();
            root.Margin = new SW.Thickness(20, 16, 20, 16);

            // ---- Header ----
            WC.TextBlock h = new WC.TextBlock();
            h.Text = "Set Datum"; h.FontSize = 20; h.FontWeight = SW.FontWeights.SemiBold;
            root.Children.Add(h);
            bool hasCrs = !string.IsNullOrEmpty(currentCrs);
            h.Text = hasCrs ? "Change Datum" : "Set Datum";
            WC.TextBlock sub = Ui.Muted(hasCrs ? "Replace this model's map coordinate system (WGS 84 / UTM). Nothing in the model moves."
                                            : "Give this model a map coordinate system (WGS 84 / UTM). Nothing in the model moves.");
            sub.Margin = new SW.Thickness(0, 2, 0, 14);
            root.Children.Add(sub);

            // ---- Card: current model ----
            WC.Grid cur = Ui.FormGrid(170);
            Ui.AddRow(cur, "Model", Ui.Value(model));
            Ui.AddRow(cur, "Coordinate system", Ui.Value(hasCrs ? currentCrs : "none"));
            Ui.AddRow(cur, "Active location", Ui.Value(activeLoc));
            Ui.AddRow(cur, "Internal origin (shared)", Ui.Value("E " + originE.ToString("N3", CultureInfo.InvariantCulture) +
                                                          "    N " + originN.ToString("N3", CultureInfo.InvariantCulture)));
            Ui.AddRow(cur, "Latitude / longitude", Ui.Value(Geo.Deg(lat) + ", " + Geo.Deg(lon) +
                                                      (defaultSite ? "   (Revit default, not set)" : "")));
            root.Children.Add(Ui.Card("CURRENT MODEL", cur));

            // ---- Card: new coordinate system ----
            WC.Grid crs = Ui.FormGrid(170);
            rbZone.Content = "UTM zone (WGS 84)"; rbZone.GroupName = "mode"; rbZone.IsChecked = true;
            rbZone.VerticalAlignment = SW.VerticalAlignment.Center;
            // Suggest the zone from the model's latitude/longitude, unless it's still Revit's default
            int suggest = Math.Max(1, Math.Min(60, (int)Math.Floor((lon * 180 / Math.PI + 180) / 6) + 1));
            bool north = lat >= 0;
            for (int z = 1; z <= 60; z++) cbZone.Items.Add("UTM84-" + z + "N");
            for (int z = 1; z <= 60; z++) cbZone.Items.Add("UTM84-" + z + "S");
            SetupCombo(cbZone);
            cbZone.IsTextSearchEnabled = false;   // the list is filtered as you type instead (see FilterZones)
            cbZone.Text = defaultSite ? "" : "UTM84-" + suggest + (north ? "N" : "S");
            zoneMsg.Text = defaultSite ? "Type or pick your project's zone, e.g. 37N, 31N, UTM84-18S."
                                       : "Type or pick, e.g. 37N or 18S.  Suggested from the model's latitude/longitude.";
            Ui.AddRow(crs, rbZone, Ui.Stack(cbZone, Hint(zoneMsg)));

            rbCopy.Content = "Copy from model"; rbCopy.GroupName = "mode";
            rbCopy.VerticalAlignment = SW.VerticalAlignment.Center;
            rbCopy.IsEnabled = sources.Count > 0;
            foreach (DatumSource s in sources) cbSrc.Items.Add(s);
            SetupCombo(cbSrc);
            WC.TextSearch.SetTextPath(cbSrc, "Label");
            cbSrc.DisplayMemberPath = "Label";
            if (sources.Count > 0) cbSrc.SelectedIndex = 0;
            srcMsg.Text = sources.Count > 0 ? "A linked or open model with a coordinate system. Copies its exact definition."
                                            : "No linked or open model has a coordinate system.";
            Ui.AddRow(crs, rbCopy, Ui.Stack(cbSrc, Hint(srcMsg)));
            root.Children.Add(Ui.Card("NEW COORDINATE SYSTEM", crs));

            // ---- Card: location ----
            WC.StackPanel loc = new WC.StackPanel();
            chkSite.IsChecked = true;
            chkSite.Margin = new SW.Thickness(0, 0, 0, 10);
            loc.Children.Add(chkSite);
            WC.Grid tzGrid = Ui.FormGrid(170);
            for (double v = -12; v <= 14; v += 0.5) cbTz.Items.Add(Geo.TzText(v));
            SetupCombo(cbTz);
            cbTz.Width = 110; cbTz.HorizontalAlignment = SW.HorizontalAlignment.Left;
            cbTz.Text = Geo.TzText(defaultSite ? TimeZoneInfo.Local.BaseUtcOffset.TotalHours : tz);
            tzLabel.Text = "Time zone (UTC)"; tzLabel.VerticalAlignment = SW.VerticalAlignment.Center;
            tzMsg.Text = "Hours from UTC, e.g. +3, -5, +5.5.";
            Ui.AddRow(tzGrid, tzLabel, Ui.Stack(cbTz, Hint(tzMsg)));
            tzGrid.Margin = new SW.Thickness(24, 0, 0, 0);
            loc.Children.Add(tzGrid);
            root.Children.Add(Ui.Card("LOCATION", loc));

            // ---- Preview ----
            SW.Controls.Border pv = new WC.Border();
            pv.Background = Ui.InfoBg; pv.CornerRadius = new SW.CornerRadius(8);
            pv.Padding = new SW.Thickness(14, 10, 14, 10); pv.Margin = new SW.Thickness(0, 0, 0, 12);
            preview.Foreground = Ui.InfoText; preview.TextWrapping = SW.TextWrapping.Wrap;
            pv.Child = preview;
            root.Children.Add(pv);

            // ---- Footer ----
            WC.DockPanel foot = new WC.DockPanel();
            WC.StackPanel buttons = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
            WC.DockPanel.SetDock(buttons, WC.Dock.Right);
            WC.Button cancel = Ui.Button("Cancel", false); cancel.IsCancel = true;
            // Not the default button: Enter never runs the change (in a list it picks the highlighted item)
            okButton = Ui.Button(hasCrs ? "Change datum" : "Set datum", true);
            okButton.Margin = new SW.Thickness(8, 0, 0, 0);
            okButton.Click += delegate { if (Build(true)) { DialogResult = true; } };
            buttons.Children.Add(cancel); buttons.Children.Add(okButton);
            foot.Children.Add(buttons);
            WC.TextBlock note = Ui.Muted("Verified after the change; any difference rolls it back. One undo step, nothing saved.");
            note.FontSize = 11.5; note.TextWrapping = SW.TextWrapping.Wrap; note.Margin = new SW.Thickness(0, 0, 12, 0);
            note.VerticalAlignment = SW.VerticalAlignment.Center;
            foot.Children.Add(note);
            root.Children.Add(foot);

            Content = root;

            // ---- Events ----
            SW.RoutedEventHandler upd = delegate { Build(false); };
            rbZone.Checked += upd; rbCopy.Checked += upd;
            chkSite.Checked += upd; chkSite.Unchecked += upd;
            cbZone.SelectionChanged += delegate { Dispatcher.BeginInvoke(new Action(() => Build(false))); };
            cbSrc.SelectionChanged += delegate { Dispatcher.BeginInvoke(new Action(() => Build(false))); };
            cbTz.SelectionChanged += delegate { Dispatcher.BeginInvoke(new Action(() => Build(false))); };
            cbZone.AddHandler(WC.Primitives.TextBoxBase.TextChangedEvent, new WC.TextChangedEventHandler(delegate { FilterZones(); Build(false); }));
            cbZone.DropDownClosed += delegate { ClearZoneFilter(); };
            foreach (WC.ComboBox cb in new[] { cbZone, cbSrc, cbTz })
            {
                WC.ComboBox box = cb;
                box.PreviewKeyDown += (sender, args) => { if (args.Key == WI.Key.Enter || args.Key == WI.Key.Return) { PickHighlighted(box); args.Handled = true; } };
            }
            cbSrc.AddHandler(WC.Primitives.TextBoxBase.TextChangedEvent, new WC.TextChangedEventHandler(delegate { Build(false); }));
            cbTz.AddHandler(WC.Primitives.TextBoxBase.TextChangedEvent, new WC.TextChangedEventHandler(delegate { Build(false); }));
            Loaded += delegate { Build(false); };
        }

        // Reads the controls, updates enabled states and the preview. Returns true when the input is valid.
        bool Build(bool final)
        {
            if (okButton == null) return false;
            bool zoneMode = rbZone.IsChecked == true;
            bool setSite = chkSite.IsChecked == true;
            cbZone.IsEnabled = zoneMode;
            cbSrc.IsEnabled = !zoneMode && sources.Count > 0;
            cbTz.IsEnabled = zoneMode && setSite;
            tzLabel.Opacity = cbTz.IsEnabled ? 1 : 0.5;
            // A TextBlock, not a plain string, so a long label wraps instead of being cut off
            chkSite.Content = new WC.TextBlock
            {
                TextWrapping = SW.TextWrapping.Wrap,
                Text = zoneMode ? "Also set latitude / longitude (from the model's coordinates) and time zone"
                                : "Also copy latitude / longitude and time zone from that model"
            };

            DatumChoice c = new DatumChoice { FromZone = zoneMode, SetSite = setSite };
            string error = null;
            ResetMsg(zoneMsg); ResetMsg(srcMsg); ResetMsg(tzMsg);

            if (zoneMode)
            {
                int zone; bool north;
                if (string.IsNullOrWhiteSpace(cbZone.Text))
                {
                    error = "Pick or type the UTM zone of the project.";   // not an error yet, just nothing chosen
                }
                else if (!ParseZone(cbZone.Text, out zone, out north))
                {
                    error = "Not a UTM zone. Type 1-60 with N or S, e.g. 37N or UTM84-38N.";
                    SetError(zoneMsg, error);
                }
                else
                {
                    c.Zone = zone; c.North = north; c.ZoneKey = "UTM84-" + zone + (north ? "N" : "S");
                    double lat, lon;
                    Geo.UtmToLatLon(originE, originN, zone, north, out lat, out lon);
                    c.Lat = lat; c.Lon = lon;
                    if (setSite)
                    {
                        double tz;
                        if (!ParseTz(cbTz.Text, out tz)) { error = "Time zone must be a number of hours between -12 and +14."; SetError(tzMsg, error); }
                        else
                        {
                            c.Tz = tz;
                            // A hint, not an error: time zones follow borders, but a big gap usually means a leftover default
                            double solar = Math.Round(lon * 180 / Math.PI / 15);
                            if (Math.Abs(tz - solar) > 2)
                                tzMsg.Text = "Check: longitude " + Geo.Deg(lon) + " is usually around UTC" + Geo.TzText(solar) + ".";
                        }
                    }
                }
            }
            else
            {
                DatumSource s = cbSrc.SelectedItem as DatumSource;
                if (s == null)
                    s = sources.FirstOrDefault(x => string.Equals(x.Label, cbSrc.Text, StringComparison.OrdinalIgnoreCase));
                if (s == null) { error = "Pick a model from the list."; SetError(srcMsg, error); }
                else { c.Source = s; c.Lat = s.Lat; c.Lon = s.Lon; c.Tz = s.Tz; }
            }

            if (error != null)
            {
                preview.Text = string.IsNullOrWhiteSpace(cbZone.Text) && zoneMode ? "Pick or type a UTM zone to continue." : "Fix the highlighted field to continue.";
                okButton.IsEnabled = false;
                return false;
            }

            string what = zoneMode ? c.ZoneKey : c.Source.CrsId + "  (exact definition from " + Short(c.Source.Label) + ")";
            preview.Text = "Will set:  " + what + "\n" +
                (setSite ? "Latitude " + Geo.Deg(c.Lat) + ",  longitude " + Geo.Deg(c.Lon) +
                           ",  time zone UTC" + Geo.TzText(c.Tz)
                         : "Latitude / longitude / time zone stay as they are.");
            okButton.IsEnabled = true;
            if (final) Choice = c;
            return true;
        }

        static string Short(string label) { int i = label.IndexOf("   ("); return i > 0 ? label.Substring(0, i) : label; }

        static bool ParseZone(string text, out int zone, out bool north)
        {
            zone = 0; north = true;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim().ToUpperInvariant().Replace(" ", "");
            Match m = Regex.Match(t, @"^(?:UTM(?:84|WGS84)?[-_]?|ZONE)?(\d{1,2})([NS])?$");
            if (!m.Success) return false;
            zone = int.Parse(m.Groups[1].Value);
            north = m.Groups[2].Value != "S";
            return zone >= 1 && zone <= 60;
        }

        static bool ParseTz(string text, out double tz)
        {
            tz = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim().Replace("UTC", "").Replace("GMT", "").Replace(" ", "").Replace(",", ".");
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out tz)) return false;
            return tz >= -12 && tz <= 14;
        }

        // ---------- zone list filtering ----------

        bool filtering;

        // The zone part of what was typed: "UTM84-37N" -> "37N", "utm 37" -> "37", "zone 3" -> "3"
        static string ZoneKeyOf(string text)
        {
            string t = (text ?? "").Trim().ToUpperInvariant().Replace(" ", "");
            return Regex.Replace(t, @"^(?:UTM(?:84|WGS84)?[-_]?|ZONE)", "");
        }

        // Shows only the zones that start with what was typed (after "UTM84-"), and opens the list while typing.
        // Typing "37" shows UTM84-37N and UTM84-37S; "3" shows zones 3 and 30-39.
        void FilterZones()
        {
            if (filtering) return;
            filtering = true;
            try
            {
                string text = cbZone.Text ?? "";
                WC.TextBox tb = cbZone.Template == null ? null : cbZone.Template.FindName("PART_EditableTextBox", cbZone) as WC.TextBox;
                int caret = tb != null ? tb.CaretIndex : text.Length;
                string key = ZoneKeyOf(text);
                bool exact = cbZone.SelectedItem is string && string.Equals((string)cbZone.SelectedItem, text, StringComparison.OrdinalIgnoreCase);
                // Text that is exactly a list item came from picking one (arrow keys or a click): keep the list as it is
                if (exact) return;
                if (key.Length == 0) cbZone.Items.Filter = null;
                else cbZone.Items.Filter = o => ((string)o).Substring(6).StartsWith(key, StringComparison.OrdinalIgnoreCase);
                if (cbZone.Text != text) cbZone.Text = text;   // filtering can clear the text of an editable box
                bool any = cbZone.Items.Cast<object>().Any();
                if (cbZone.IsKeyboardFocusWithin && key.Length > 0) cbZone.IsDropDownOpen = any;
                if (tb != null) { tb.SelectionLength = 0; tb.CaretIndex = Math.Min(caret, text.Length); }
            }
            finally { filtering = false; }
        }

        void ClearZoneFilter()
        {
            if (filtering || cbZone.Items.Filter == null) return;
            filtering = true;
            try
            {
                string text = cbZone.Text ?? "";
                cbZone.Items.Filter = null;
                if (cbZone.Text != text) cbZone.Text = text;
            }
            finally { filtering = false; }
        }

        // Enter in a list: take the highlighted item (or the first match when nothing is highlighted) and close the list
        void PickHighlighted(WC.ComboBox cb)
        {
            if (cb.IsDropDownOpen)
            {
                List<object> shown = cb.Items.Cast<object>().ToList();
                if ((cb.SelectedItem == null || !shown.Contains(cb.SelectedItem)) && shown.Count > 0 &&
                    !(cb == cbZone && ZoneKeyOf(cb.Text).Length == 0))
                    cb.SelectedItem = shown[0];
                cb.IsDropDownOpen = false;
            }
            Build(false);
        }

        // ---------- small UI helpers ----------

        static void SetupCombo(WC.ComboBox cb)
        {
            cb.IsEditable = true;
            cb.IsTextSearchEnabled = true;
            cb.StaysOpenOnEdit = true;
            cb.Height = 30;
            cb.Padding = new SW.Thickness(6, 4, 6, 4);
            cb.VerticalContentAlignment = SW.VerticalAlignment.Center;
            cb.MaxDropDownHeight = 260;
        }

        static WC.TextBlock Hint(WC.TextBlock t)
        {
            t.FontSize = 11.5; t.Foreground = TextMuted; t.TextWrapping = SW.TextWrapping.Wrap;
            t.Margin = new SW.Thickness(2, 4, 0, 0);
            t.Tag = t.Text;   // original hint, restored when an error clears
            return t;
        }

        static void SetError(WC.TextBlock t, string msg) { t.Text = msg; t.Foreground = ErrorText; }
        static void ResetMsg(WC.TextBlock t) { if (t.Tag is string) t.Text = (string)t.Tag; t.Foreground = TextMuted; }

    }
}
