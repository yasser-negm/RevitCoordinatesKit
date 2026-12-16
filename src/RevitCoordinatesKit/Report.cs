// Revit Coordinates Kit - Coordinates Report: a read-only look at everything Revit compares when you link
// "Auto - By Shared Coordinates", for this model and for every Revit link in it.
//
// Linking by shared coordinates works without the "do not share the same coordinate system" dialog when
// SiteLocation.IsCompatibleWith says the two models are compatible. In testing that is true when:
//  1. both models have the same coordinate system (e.g. UTM84-37N), even if they were never linked before and even
//     after Reset Shared Coordinates on one of them; latitude/longitude may differ (different spots in the zone), or
//  2. neither has a coordinate system, but they were related by Acquire or Publish Coordinates. Two models without a
//     coordinate system that were never related are not compatible, even with identical latitude/longitude.
// The link instance name shows how a link was placed: "location <Site name>" or "location <Not Shared>".
// The report also checks whether each link actually sits where the shared coordinates say it should.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WM = System.Windows.Media;

namespace RevitCoordinatesKit
{
    [Transaction(TransactionMode.ReadOnly)]
    public class CoordinatesReportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uidoc = data.Application.ActiveUIDocument;
                if (uidoc == null) { TaskDialog.Show("Coordinates Report", "Open a model first."); return Result.Cancelled; }
                Document doc = uidoc.Document;
                if (doc.IsFamilyDocument) { TaskDialog.Show("Coordinates Report", "This works on project models, not families."); return Result.Cancelled; }

                CoordinatesReport r = CoordinatesReport.Build(doc);
                new ReportWindow(r, data.Application.MainWindowHandle).ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Coordinates Report", "Something went wrong:\n\n" + ex.Message);
                return Result.Failed;
            }
        }
    }

    enum LinkState { Ok, Dialog, NotShared, Moved, NotLoaded }

    class LocationInfo
    {
        public string Name;
        public bool Active;
        public double E, N, Elev, Angle;   // feet / radians, shared position of the internal origin
    }

    class LinkInfo
    {
        public string Name = "", Placement = "";
        public bool Loaded;
        public string Crs = "", LatLon = "";
        public bool Compatible;
        public double DeviationFt = -1;    // how far the link is from where shared coordinates put it
        public LinkState State;
        public string Verdict = "";
    }

    class CoordinatesReport
    {
        public string Title = "", Crs = "", LatLon = "", TimeZone = "", PlaceName = "";
        public bool DefaultSite;
        public string ActiveLocation = "";
        public List<LocationInfo> Locations = new List<LocationInfo>();
        public XYZ SurveyShared, SurveyInternal, BaseShared, BaseInternal;
        public List<LinkInfo> Links = new List<LinkInfo>();

        const double MovedTolFt = 1.0 / Geo.FtToMm;   // 1 mm

        public static CoordinatesReport Build(Document doc)
        {
            CoordinatesReport r = new CoordinatesReport();
            SiteLocation site = doc.SiteLocation;
            r.Title = doc.Title;
            r.Crs = string.IsNullOrEmpty(site.GeoCoordinateSystemId) ? "none" : site.GeoCoordinateSystemId;
            r.DefaultSite = Geo.IsRevitDefaultSite(site.Latitude, site.Longitude);
            r.LatLon = Geo.Deg(site.Latitude) + ", " + Geo.Deg(site.Longitude);
            r.TimeZone = "UTC" + Geo.TzText(site.TimeZone);
            r.PlaceName = site.PlaceName ?? "";
            r.ActiveLocation = doc.ActiveProjectLocation.Name;

            foreach (ProjectLocation l in doc.ProjectLocations)
            {
                ProjectPosition p = l.GetProjectPosition(XYZ.Zero);
                r.Locations.Add(new LocationInfo
                {
                    Name = l.Name, Active = l.Name == r.ActiveLocation,
                    E = p.EastWest, N = p.NorthSouth, Elev = p.Elevation, Angle = p.Angle
                });
            }

            BasePoint sp = BasePoint.GetSurveyPoint(doc), pb = BasePoint.GetProjectBasePoint(doc);
            r.SurveyShared = sp.SharedPosition; r.SurveyInternal = sp.Position;
            r.BaseShared = pb.SharedPosition; r.BaseInternal = pb.Position;

            foreach (RevitLinkInstance li in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>()
                                                                               .OrderBy(x => x.Name))
                r.Links.Add(CheckLink(doc, li));
            return r;
        }

        static LinkInfo CheckLink(Document doc, RevitLinkInstance li)
        {
            LinkInfo k = new LinkInfo();
            k.Name = li.Name ?? "";
            string placement = Geo.LinkPlacement(li);
            string sharedSite = Geo.SharedSiteName(li);
            k.Placement = placement == null ? "(unknown)" : placement;

            Document ld = li.GetLinkDocument();
            if (ld == null)
            {
                k.State = LinkState.NotLoaded;
                k.Verdict = "Not loaded. Reload it to check its coordinates.";
                return k;
            }
            k.Loaded = true;
            SiteLocation ls = ld.SiteLocation;
            k.Crs = string.IsNullOrEmpty(ls.GeoCoordinateSystemId) ? "none" : ls.GeoCoordinateSystemId;
            k.LatLon = Geo.Deg(ls.Latitude) + ", " + Geo.Deg(ls.Longitude);
            k.Compatible = doc.SiteLocation.IsCompatibleWith(ls);

            // Where the link is vs where shared coordinates put it.
            // The site in "location <site>" is a named location of the linked model, placed on the host's active
            // location. The host's location of the same name and the link's active location are tried too, and the
            // closest match counts, so a site that exists in both models (or only in one) is handled either way.
            List<ProjectLocation> hostLocs = new List<ProjectLocation> { doc.ActiveProjectLocation };
            List<ProjectLocation> linkLocs = new List<ProjectLocation>();
            if (sharedSite != null)
            {
                ProjectLocation l = NamedLocation(ld, sharedSite);
                if (l != null) linkLocs.Add(l);
                ProjectLocation h = NamedLocation(doc, sharedSite);
                if (h != null && !h.Id.Equals(doc.ActiveProjectLocation.Id)) hostLocs.Add(h);
            }
            if (!linkLocs.Any(l => l.Id.Equals(ld.ActiveProjectLocation.Id))) linkLocs.Add(ld.ActiveProjectLocation);

            double best = -1;
            Transform inst = li.GetTotalTransform();
            foreach (ProjectLocation hl in hostLocs)
                foreach (ProjectLocation ll in linkLocs)
                {
                    try
                    {
                        Transform hostToShared = hl.GetTotalTransform().Inverse;
                        Transform linkToShared = ll.GetTotalTransform().Inverse;
                        double max = 0;
                        foreach (XYZ p in new[] { XYZ.Zero, new XYZ(328, 0, 0), new XYZ(0, 328, 0), new XYZ(0, 0, 33) })
                        {
                            XYZ a = hostToShared.OfPoint(inst.OfPoint(p));
                            XYZ b = linkToShared.OfPoint(p);
                            max = Math.Max(max, a.DistanceTo(b));
                        }
                        if (best < 0 || max < best) best = max;
                    }
                    catch (Exception) { }
                }
            k.DeviationFt = best;

            bool aligned = k.DeviationFt >= 0 && k.DeviationFt <= MovedTolFt;
            string dev = k.DeviationFt < 0 ? "unknown" : Geo.Distance(k.DeviationFt);

            if (!k.Compatible)
            {
                k.State = LinkState.Dialog;
                bool hostNone = string.IsNullOrEmpty(doc.SiteLocation.GeoCoordinateSystemId), linkNone = k.Crs == "none";
                k.Verdict = "Not compatible (this model: " + doc.SiteLocation.GeoCoordinateSystemIdOrNone() + ", link: " + k.Crs + "). " +
                            "Linking by shared coordinates shows the \"do not share the same coordinate system\" dialog. " +
                            (hostNone && linkNone
                                ? "Neither model has a coordinate system, so Revit needs them related by Acquire or Publish Coordinates, " +
                                  "or give both the same datum with Set Datum."
                                : "Give both models the same coordinate system, e.g. Set Datum > Copy from model.");
            }
            else if (sharedSite != null && aligned)
            {
                k.State = LinkState.Ok;
                k.Verdict = "Same coordinate system, placed on site \"" + sharedSite + "\", and it sits exactly where the shared coordinates say.";
            }
            else if (sharedSite != null)
            {
                k.State = LinkState.Moved;
                k.Verdict = "Same coordinate system and placed on site \"" + sharedSite + "\", but it sits " + dev +
                            " from where the shared coordinates put it. Revit normally keeps such a link on its site, so check the link's " +
                            "position and the site in Manage > Location, and Manage Links > Save Positions if the link was changed.";
            }
            else
            {
                k.State = LinkState.NotShared;
                k.Verdict = (aligned
                                ? "Same coordinate system and it sits exactly where the shared coordinates say, "
                                : "Same coordinate system, " + dev + " from its shared position, ") +
                            "but it was not placed by shared coordinates (<Not Shared>). The models are compatible, so linking it again " +
                            "Auto - By Shared Coordinates works without the dialog.";
            }
            return k;
        }

        static ProjectLocation NamedLocation(Document d, string name)
        {
            return d.ProjectLocations.Cast<ProjectLocation>()
                    .FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        public string ToText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("COORDINATES REPORT - " + Title);
            sb.AppendLine("Coordinate system: " + Crs);
            sb.AppendLine("Latitude / longitude: " + LatLon + (DefaultSite ? "  (Revit default, not set)" : ""));
            sb.AppendLine("Time zone: " + TimeZone + (PlaceName.Length > 0 ? "   Place: " + PlaceName : ""));
            sb.AppendLine("Active location: " + ActiveLocation);
            sb.AppendLine("Survey point (shared, m): " + PtM(SurveyShared));
            sb.AppendLine("Project base point (shared, m): " + PtM(BaseShared));
            sb.AppendLine();
            sb.AppendLine("Named locations (shared position of the internal origin):");
            foreach (LocationInfo l in Locations)
                sb.AppendLine("  " + l.Name + (l.Active ? " (active)" : "") + ": E " + Geo.M(l.E) + "  N " + Geo.M(l.N) +
                              "  Elev " + Geo.M(l.Elev) + "  Angle " + Geo.AngleText(l.Angle));
            sb.AppendLine();
            sb.AppendLine("Revit links: " + Links.Count);
            foreach (LinkInfo k in Links)
            {
                sb.AppendLine("  [" + StateText(k.State) + "] " + k.Name);
                if (k.Loaded)
                    sb.AppendLine("     Coordinate system " + k.Crs + ", lat/long " + k.LatLon + ", compatible: " + (k.Compatible ? "yes" : "no") +
                                  ", offset from shared position: " + (k.DeviationFt < 0 ? "unknown" : Geo.Distance(k.DeviationFt)));
                sb.AppendLine("     " + k.Verdict);
            }
            return sb.ToString();
        }

        public static string PtM(XYZ p)
        {
            return "E " + Geo.M(p.X) + "  N " + Geo.M(p.Y) + "  Elev " + Geo.M(p.Z);
        }

        public static string StateText(LinkState s)
        {
            switch (s)
            {
                case LinkState.Ok: return "OK";
                case LinkState.Dialog: return "Different coordinate system";
                case LinkState.NotShared: return "Not shared";
                case LinkState.Moved: return "Moved";
                default: return "Not loaded";
            }
        }
    }

    static class SiteExt
    {
        public static string GeoCoordinateSystemIdOrNone(this SiteLocation s)
        {
            return string.IsNullOrEmpty(s.GeoCoordinateSystemId) ? "none" : s.GeoCoordinateSystemId;
        }
    }

    // ================= The window =================
    class ReportWindow : SW.Window
    {
        readonly CoordinatesReport report;

        public ReportWindow(CoordinatesReport r, IntPtr owner)
        {
            report = r;
            Ui.Setup(this, "Coordinates Report - Revit Coordinates Kit", owner);
            Width = 760;
            Height = 780;
            MinWidth = 560;
            MinHeight = 400;

            WC.DockPanel root = new WC.DockPanel { Margin = new SW.Thickness(20, 16, 20, 16) };

            // ---- Header ----
            WC.StackPanel head = new WC.StackPanel { Margin = new SW.Thickness(0, 0, 0, 12) };
            head.Children.Add(Ui.Heading("Coordinates Report", 20));
            WC.TextBlock sub = Ui.Muted(r.Title + "   ·   read-only, nothing in the model is changed");
            sub.Margin = new SW.Thickness(0, 2, 0, 0);
            head.Children.Add(sub);
            WC.DockPanel.SetDock(head, WC.Dock.Top);
            root.Children.Add(head);

            // ---- Footer ----
            WC.DockPanel foot = new WC.DockPanel { Margin = new SW.Thickness(0, 12, 0, 0) };
            WC.StackPanel buttons = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
            WC.DockPanel.SetDock(buttons, WC.Dock.Right);
            WC.Button copy = Ui.Button("Copy as text", false);
            WC.Button close = Ui.Button("Close", true);
            close.Margin = new SW.Thickness(8, 0, 0, 0);
            close.IsCancel = true; close.IsDefault = true;
            close.Click += delegate { Close(); };
            WC.TextBlock copied = Ui.Muted("");
            copied.VerticalAlignment = SW.VerticalAlignment.Center;
            copy.Click += delegate
            {
                try { SW.Clipboard.SetText(report.ToText()); copied.Text = "Copied to the clipboard."; }
                catch (Exception ex) { copied.Text = "Couldn't copy: " + ex.Message; }
            };
            buttons.Children.Add(copy);
            buttons.Children.Add(close);
            foot.Children.Add(buttons);
            foot.Children.Add(copied);
            WC.DockPanel.SetDock(foot, WC.Dock.Bottom);
            root.Children.Add(foot);

            // ---- Body ----
            WC.StackPanel body = new WC.StackPanel();
            body.Children.Add(Summary());
            body.Children.Add(LinksCard());
            body.Children.Add(ModelCard());
            body.Children.Add(LocationsCard());
            body.Children.Add(Explainer());
            WC.ScrollViewer sv = new WC.ScrollViewer
            {
                Content = body,
                VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = WC.ScrollBarVisibility.Disabled,
                Padding = new SW.Thickness(0, 0, 6, 0)
            };
            root.Children.Add(sv);
            Content = root;
        }

        SW.UIElement Summary()
        {
            int ok = report.Links.Count(k => k.State == LinkState.Ok);
            int dlg = report.Links.Count(k => k.State == LinkState.Dialog);
            int ns = report.Links.Count(k => k.State == LinkState.NotShared || k.State == LinkState.Moved);
            int nl = report.Links.Count(k => k.State == LinkState.NotLoaded);

            string text;
            if (report.Links.Count == 0)
                text = "No Revit links in this model. Link the model you want to compare with, then run the report again.";
            else
            {
                List<string> parts = new List<string>();
                if (ok > 0) parts.Add(ok + " OK");
                if (dlg > 0) parts.Add(dlg + " with a different coordinate system");
                if (ns > 0) parts.Add(ns + " not shared or moved");
                if (nl > 0) parts.Add(nl + " not loaded");
                text = report.Links.Count + (report.Links.Count == 1 ? " Revit link: " : " Revit links: ") + string.Join(", ", parts) + ".";
            }
            WC.Border b = new WC.Border
            {
                Background = dlg > 0 ? Ui.ErrorSoft : ns > 0 ? Ui.WarnSoft : report.Links.Count > 0 ? Ui.OkSoft : Ui.InfoBg,
                CornerRadius = new SW.CornerRadius(8), Padding = new SW.Thickness(14, 10, 14, 10),
                Margin = new SW.Thickness(0, 0, 0, 12)
            };
            b.Child = new WC.TextBlock
            {
                Text = text, TextWrapping = SW.TextWrapping.Wrap, FontWeight = SW.FontWeights.SemiBold,
                Foreground = dlg > 0 ? Ui.ErrorText : ns > 0 ? Ui.WarnText : report.Links.Count > 0 ? Ui.OkText : Ui.InfoText
            };
            return b;
        }

        SW.UIElement ModelCard()
        {
            WC.Grid g = Ui.FormGrid(190);
            Ui.AddRow(g, "Coordinate system", Ui.Value(report.Crs));
            Ui.AddRow(g, "Latitude / longitude", Ui.Value(report.LatLon + (report.DefaultSite ? "   (Revit default, never set)" : "")));
            Ui.AddRow(g, "Time zone", Ui.Value(report.TimeZone + (report.PlaceName.Length > 0 ? "   ·   " + report.PlaceName : "")));
            Ui.AddRow(g, "Active location", Ui.Value(report.ActiveLocation));
            Ui.AddRow(g, "Survey point (shared, m)", Ui.Value(CoordinatesReport.PtM(report.SurveyShared)));
            Ui.AddRow(g, "Project base point (shared, m)", Ui.Value(CoordinatesReport.PtM(report.BaseShared)));
            return Ui.Card("THIS MODEL", g);
        }

        SW.UIElement LocationsCard()
        {
            WC.StackPanel p = new WC.StackPanel();
            foreach (LocationInfo l in report.Locations)
            {
                WC.DockPanel line = new WC.DockPanel { Margin = new SW.Thickness(0, 0, 0, 6) };
                WC.TextBlock name = Ui.Value(l.Name + (l.Active ? "  (active)" : ""));
                name.Width = 190;
                line.Children.Add(name);
                line.Children.Add(new WC.TextBlock
                {
                    Text = "E " + Geo.M(l.E) + "   N " + Geo.M(l.N) + "   Elev " + Geo.M(l.Elev) + "   Angle " + Geo.AngleText(l.Angle),
                    TextWrapping = SW.TextWrapping.Wrap
                });
                p.Children.Add(line);
            }
            WC.TextBlock note = Ui.Muted("Shared position of the internal origin, in metres.");
            note.FontSize = 11.5;
            p.Children.Add(note);
            return Ui.Card("NAMED LOCATIONS (" + report.Locations.Count + ")", p);
        }

        // Which links the list shows. Unloaded links are hidden by default, because big federated models
        // often have many of them and they carry no coordinate information.
        enum LinkFilter { Loaded, Problems, NotLoaded, All }

        static bool Shows(LinkFilter f, LinkInfo k)
        {
            switch (f)
            {
                case LinkFilter.Loaded: return k.Loaded;
                case LinkFilter.Problems: return k.State == LinkState.Dialog || k.State == LinkState.NotShared || k.State == LinkState.Moved;
                case LinkFilter.NotLoaded: return !k.Loaded;
                default: return true;
            }
        }

        SW.UIElement LinksCard()
        {
            WC.StackPanel outer = new WC.StackPanel();
            WC.StackPanel list = new WC.StackPanel();

            if (report.Links.Count == 0)
            {
                outer.Children.Add(Ui.Muted("None."));
                return Ui.Card("REVIT LINKS (0)", outer);
            }

            WC.WrapPanel filters = new WC.WrapPanel { Margin = new SW.Thickness(0, 0, 0, 10) };
            LinkFilter start = report.Links.Any(k => k.Loaded) ? LinkFilter.Loaded : LinkFilter.All;
            foreach (LinkFilter f in new[] { LinkFilter.Loaded, LinkFilter.Problems, LinkFilter.NotLoaded, LinkFilter.All })
            {
                int n = report.Links.Count(k => Shows(f, k));
                string label = f == LinkFilter.Loaded ? "Loaded" : f == LinkFilter.Problems ? "Problems" : f == LinkFilter.NotLoaded ? "Not loaded" : "All";
                WC.RadioButton rb = new WC.RadioButton
                {
                    Content = label + " (" + n + ")", GroupName = "linkFilter", IsChecked = f == start,
                    Margin = new SW.Thickness(0, 0, 18, 4), VerticalContentAlignment = SW.VerticalAlignment.Center
                };
                LinkFilter mine = f;
                rb.Checked += delegate { FillLinks(list, mine); };
                filters.Children.Add(rb);
            }
            outer.Children.Add(filters);
            outer.Children.Add(list);
            FillLinks(list, start);
            return Ui.Card("REVIT LINKS (" + report.Links.Count + ")", outer);
        }

        void FillLinks(WC.StackPanel p, LinkFilter filter)
        {
            p.Children.Clear();
            List<LinkInfo> shown = report.Links.Where(k => Shows(filter, k)).ToList();
            if (shown.Count == 0) p.Children.Add(Ui.Muted("No links in this group."));
            foreach (LinkInfo k in shown)
            {
                if (!k.Loaded)
                {
                    // One compact line per unloaded link instead of a full card
                    WC.DockPanel row = new WC.DockPanel { Margin = new SW.Thickness(0, 0, 0, 6) };
                    WM.Brush gbg, gfg;
                    StateColours(k.State, out gbg, out gfg);
                    WC.Border b = Ui.Badge(CoordinatesReport.StateText(k.State), gbg, gfg);
                    b.Margin = new SW.Thickness(10, 0, 0, 0);
                    WC.DockPanel.SetDock(b, WC.Dock.Right);
                    row.Children.Add(b);
                    row.Children.Add(new WC.TextBlock { Text = k.Name, TextWrapping = SW.TextWrapping.Wrap, VerticalAlignment = SW.VerticalAlignment.Center });
                    p.Children.Add(row);
                    continue;
                }

                WC.Border item = new WC.Border
                {
                    Background = WM.Brushes.White, BorderBrush = Ui.LineBrush, BorderThickness = new SW.Thickness(1),
                    CornerRadius = new SW.CornerRadius(8), Padding = new SW.Thickness(12, 10, 12, 12),
                    Margin = new SW.Thickness(0, 0, 0, 10)
                };
                WC.StackPanel s = new WC.StackPanel();

                WC.DockPanel top = new WC.DockPanel();
                WM.Brush bg, fg;
                StateColours(k.State, out bg, out fg);
                WC.Border badge = Ui.Badge(CoordinatesReport.StateText(k.State), bg, fg);
                badge.Margin = new SW.Thickness(10, 0, 0, 0);
                WC.DockPanel.SetDock(badge, WC.Dock.Right);
                top.Children.Add(badge);
                top.Children.Add(new WC.TextBlock { Text = k.Name, FontWeight = SW.FontWeights.SemiBold, TextWrapping = SW.TextWrapping.Wrap });
                s.Children.Add(top);

                WC.Grid g = Ui.FormGrid(170);
                g.Margin = new SW.Thickness(0, 8, 0, 0);
                Ui.AddRow(g, "Placement", new WC.TextBlock { Text = k.Placement, TextWrapping = SW.TextWrapping.Wrap });
                Ui.AddRow(g, "Coordinate system", new WC.TextBlock { Text = k.Crs });
                Ui.AddRow(g, "Latitude / longitude", new WC.TextBlock { Text = k.LatLon });
                Ui.AddRow(g, "Compatible with this model", new WC.TextBlock { Text = k.Compatible ? "Yes" : "No", Foreground = k.Compatible ? Ui.OkText : Ui.ErrorText, FontWeight = SW.FontWeights.SemiBold });
                Ui.AddRow(g, "Offset from shared position", new WC.TextBlock { Text = k.DeviationFt < 0 ? "unknown" : Geo.Distance(k.DeviationFt) });
                s.Children.Add(g);

                WC.TextBlock verdict = new WC.TextBlock { Text = k.Verdict, TextWrapping = SW.TextWrapping.Wrap, Foreground = fg, Margin = new SW.Thickness(0, 10, 0, 0) };
                s.Children.Add(verdict);
                item.Child = s;
                p.Children.Add(item);
            }
        }

        static void StateColours(LinkState s, out WM.Brush bg, out WM.Brush fg)
        {
            switch (s)
            {
                case LinkState.Ok: bg = Ui.OkSoft; fg = Ui.OkText; break;
                case LinkState.Dialog: bg = Ui.ErrorSoft; fg = Ui.ErrorText; break;
                case LinkState.NotShared:
                case LinkState.Moved: bg = Ui.WarnSoft; fg = Ui.WarnText; break;
                default: bg = Ui.GreySoft; fg = Ui.MutedBrush; break;
            }
        }

        static SW.UIElement Explainer()
        {
            WC.TextBlock t = Ui.Muted(
                "Linking \"Auto - By Shared Coordinates\" works without the \"do not share the same coordinate system\" dialog when the " +
                "two models are compatible (\"Compatible\" above). In testing that means either:\n\n" +
                "1.  Both have the same coordinate system (e.g. UTM84-37N). Nothing else is needed, even for models that were never linked before.\n\n" +
                "2.  Neither has a coordinate system, and they were related by Acquire or Publish Coordinates. Reset Shared Coordinates " +
                "removes that relation. Two such models that were never related are not compatible.\n\n" +
                "The link name shows how it was placed: location <site> (by shared coordinates) or location <Not Shared>.\n\n" +
                "Never click \"Align\" in that dialog unless you mean to overwrite this model's geolocation.");
            t.FontSize = 12;
            return Ui.Card("HOW TO READ THIS", t);
        }
    }
}
