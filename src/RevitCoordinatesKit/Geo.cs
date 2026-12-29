// Revit Coordinates Kit - shared helpers: snapshot/verify of everything that must not move,
// worksharing checks, UTM maths and formatting.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;

namespace RevitCoordinatesKit
{
    // Everything a coordinate tool must leave untouched, recorded before a change and compared after it
    class Snapshot
    {
        public string Crs;
        public double Lat, Lon, Tz;
        public string PlaceName;
        public string ActiveLocation;
        public Dictionary<string, ProjectPosition> Locations = new Dictionary<string, ProjectPosition>();
        public XYZ SurveyPos, SurveyShared, BasePos, BaseShared;
        public Dictionary<string, double> Levels = new Dictionary<string, double>();      // UniqueId -> elevation
        public Dictionary<string, string> LevelNames = new Dictionary<string, string>();  // UniqueId -> name
    }

    static class Geo
    {
        public const double Tol = 1e-6;          // feet / radians
        public const double FtToMm = 304.8;
        public const double FtToM = 0.3048;

        // Revit's default site (Boston) when nobody has set a location
        public const double DefaultLatDeg = 42.414864, DefaultLonDeg = -71.258072;

        public static Snapshot Take(Document doc)
        {
            Snapshot s = new Snapshot();
            SiteLocation site = doc.SiteLocation;
            s.Crs = site.GeoCoordinateSystemId;
            s.Lat = site.Latitude; s.Lon = site.Longitude; s.Tz = site.TimeZone;
            s.PlaceName = site.PlaceName;
            s.ActiveLocation = doc.ActiveProjectLocation.Name;
            foreach (ProjectLocation l in doc.ProjectLocations)
            {
                ProjectPosition p = l.GetProjectPosition(XYZ.Zero);
                s.Locations[l.Name] = new ProjectPosition(p.EastWest, p.NorthSouth, p.Elevation, p.Angle);
            }
            BasePoint sp = BasePoint.GetSurveyPoint(doc);
            BasePoint pb = BasePoint.GetProjectBasePoint(doc);
            s.SurveyPos = sp.Position; s.SurveyShared = sp.SharedPosition;
            s.BasePos = pb.Position; s.BaseShared = pb.SharedPosition;
            foreach (Level lv in new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>())
            {
                s.Levels[lv.UniqueId] = lv.Elevation;
                s.LevelNames[lv.UniqueId] = lv.Name;
            }
            return s;
        }

        // checkSite = false skips lat/lon/time zone (for tools that change them on purpose)
        public static List<string> Compare(Snapshot a, Snapshot b, bool checkSite)
        {
            List<string> d = new List<string>();
            foreach (KeyValuePair<string, ProjectPosition> kv in a.Locations)
            {
                ProjectPosition q;
                if (!b.Locations.TryGetValue(kv.Key, out q)) { d.Add("Location missing: " + kv.Key); continue; }
                ProjectPosition p = kv.Value;
                if (Math.Abs(p.EastWest - q.EastWest) > Tol || Math.Abs(p.NorthSouth - q.NorthSouth) > Tol ||
                    Math.Abs(p.Elevation - q.Elevation) > Tol || Math.Abs(p.Angle - q.Angle) > Tol)
                    d.Add("Location " + kv.Key + ": E " + Mm(p.EastWest) + " -> " + Mm(q.EastWest) +
                          ", N " + Mm(p.NorthSouth) + " -> " + Mm(q.NorthSouth) +
                          ", El " + Mm(p.Elevation) + " -> " + Mm(q.Elevation) +
                          ", angle " + AngleText(p.Angle) + " -> " + AngleText(q.Angle));
            }
            if (b.ActiveLocation != a.ActiveLocation) d.Add("Active location: " + a.ActiveLocation + " -> " + b.ActiveLocation);
            if (!Same(a.SurveyPos, b.SurveyPos)) d.Add("Survey point position: " + Pt(a.SurveyPos) + " -> " + Pt(b.SurveyPos));
            if (!Same(a.SurveyShared, b.SurveyShared)) d.Add("Survey point shared: " + Pt(a.SurveyShared) + " -> " + Pt(b.SurveyShared));
            if (!Same(a.BasePos, b.BasePos)) d.Add("Project base point position: " + Pt(a.BasePos) + " -> " + Pt(b.BasePos));
            if (!Same(a.BaseShared, b.BaseShared)) d.Add("Project base point shared: " + Pt(a.BaseShared) + " -> " + Pt(b.BaseShared));
            if (checkSite && (Math.Abs(a.Lat - b.Lat) > Tol || Math.Abs(a.Lon - b.Lon) > Tol))
                d.Add("Site latitude/longitude: " + Deg(a.Lat) + ", " + Deg(a.Lon) + " -> " + Deg(b.Lat) + ", " + Deg(b.Lon));
            if (checkSite && Math.Abs(a.Tz - b.Tz) > Tol) d.Add("Time zone: " + a.Tz + " -> " + b.Tz);
            foreach (KeyValuePair<string, double> kv in a.Levels)
            {
                double e;
                if (!b.Levels.TryGetValue(kv.Key, out e)) { d.Add("Level missing: " + a.LevelNames[kv.Key]); continue; }
                if (Math.Abs(kv.Value - e) > Tol) d.Add("Level " + a.LevelNames[kv.Key] + ": " + Mm(kv.Value) + " -> " + Mm(e));
            }
            return d;
        }

        // Borrows the coordinate elements in a workshared model.
        // Returns null when all are editable, else a list of "element - owner".
        public static string Borrow(Document doc)
        {
            List<ElementId> ids = new List<ElementId>();
            foreach (ProjectLocation l in doc.ProjectLocations) ids.Add(l.Id);
            ids.Add(doc.SiteLocation.Id);
            ids.Add(BasePoint.GetSurveyPoint(doc).Id);
            ids.Add(BasePoint.GetProjectBasePoint(doc).Id);

            // Detached copies have no central to borrow from; just check ownership below
            try { WorksharingUtils.CheckoutElements(doc, ids); } catch (Exception) { }

            StringBuilder sb = new StringBuilder();
            foreach (ElementId id in ids)
            {
                string owner;
                CheckoutStatus st = WorksharingUtils.GetCheckoutStatus(doc, id, out owner);
                if (st == CheckoutStatus.OwnedByOtherUser)
                {
                    Element e = doc.GetElement(id);
                    sb.AppendLine("  " + (e != null ? e.Name : id.ToString()) + " - " + owner);
                }
            }
            return sb.Length == 0 ? null : sb.ToString();
        }

        // "location <Site 1>" / "location <Not Shared>" from a link instance name, or null
        public static string LinkPlacement(RevitLinkInstance li)
        {
            string n = li.Name ?? "";
            int i = n.LastIndexOf("location", StringComparison.OrdinalIgnoreCase);
            return i < 0 ? null : n.Substring(i);
        }

        // The site name after "location", or null when not shared. Revit writes a real site without brackets
        // ("location 30-05") and only the unshared case with them ("location <Not Shared>").
        public static string SharedSiteName(RevitLinkInstance li)
        {
            string p = LinkPlacement(li);
            if (p == null) return null;
            string name = p.Substring("location".Length).Trim();
            if (name.StartsWith("<") && name.EndsWith(">")) name = name.Substring(1, name.Length - 2).Trim();
            if (name.Length == 0 || name.Equals("Not Shared", StringComparison.OrdinalIgnoreCase)) return null;
            return name;
        }

        public static bool IsRevitDefaultSite(double lat, double lon)
        {
            return Math.Abs(lat * 180 / Math.PI - DefaultLatDeg) < 0.001 && Math.Abs(lon * 180 / Math.PI - DefaultLonDeg) < 0.001;
        }

        // WGS 84 / UTM -> geographic (radians). Matches Revit's own values to 6 decimals in testing.
        // False when the coordinates are far outside the zone (e.g. 0, 0 in a south zone is beyond the pole);
        // the formula then gives nonsense numbers that must not be shown or used.
        public static bool UtmToLatLon(double e, double n, int zone, bool north, out double lat, out double lon)
        {
            double a = 6378137.0, f = 1 / 298.257223563, e2 = f * (2 - f), k0 = 0.9996, ep2 = e2 / (1 - e2);
            double x = e - 500000.0, y = north ? n : n - 10000000.0;
            double mu = (y / k0) / (a * (1 - e2 / 4 - 3 * e2 * e2 / 64 - 5 * e2 * e2 * e2 / 256));
            double e1 = (1 - Math.Sqrt(1 - e2)) / (1 + Math.Sqrt(1 - e2));
            double phi1 = mu + (3 * e1 / 2 - 27 * Math.Pow(e1, 3) / 32) * Math.Sin(2 * mu)
                        + (21 * e1 * e1 / 16 - 55 * Math.Pow(e1, 4) / 32) * Math.Sin(4 * mu)
                        + (151 * Math.Pow(e1, 3) / 96) * Math.Sin(6 * mu)
                        + (1097 * Math.Pow(e1, 4) / 512) * Math.Sin(8 * mu);
            double s = Math.Sin(phi1), c = Math.Cos(phi1), t = Math.Tan(phi1);
            double n1 = a / Math.Sqrt(1 - e2 * s * s), t1 = t * t, c1 = ep2 * c * c;
            double r1 = a * (1 - e2) / Math.Pow(1 - e2 * s * s, 1.5), d = x / (n1 * k0);
            lat = phi1 - (n1 * t / r1) * (d * d / 2 - (5 + 3 * t1 + 10 * c1 - 4 * c1 * c1 - 9 * ep2) * Math.Pow(d, 4) / 24
                  + (61 + 90 * t1 + 298 * c1 + 45 * t1 * t1 - 252 * ep2 - 3 * c1 * c1) * Math.Pow(d, 6) / 720);
            double lon0 = ((zone - 1) * 6 - 180 + 3) * Math.PI / 180;
            lon = lon0 + (d - (1 + 2 * t1 + c1) * Math.Pow(d, 3) / 6
                  + (5 - 2 * c1 + 28 * t1 - 3 * c1 * c1 + 8 * ep2 + 24 * t1 * t1) * Math.Pow(d, 5) / 120) / c;
            const double deg = Math.PI / 180;
            return Math.Abs(lat) <= 85 * deg && Math.Abs(lon - lon0) <= 30 * deg;   // UTM covers 80S to 84N; also false for NaN
        }

        // ---------- formatting ----------
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static bool Same(XYZ a, XYZ b) { return a.DistanceTo(b) <= Tol; }
        public static string Mm(double ft) { return Math.Round(ft * FtToMm, 3).ToString(Inv); }
        public static string M(double ft) { return (ft * FtToM).ToString("N3", Inv); }
        public static string Pt(XYZ p) { return Mm(p.X) + ", " + Mm(p.Y) + ", " + Mm(p.Z); }
        public static string Deg(double rad) { return Math.Round(rad * 180 / Math.PI, 6).ToString(Inv); }
        public static string AngleText(double rad) { return Math.Round(rad * 180 / Math.PI, 4).ToString(Inv) + "°"; }
        public static string TzText(double h) { return (h >= 0 ? "+" : "") + h.ToString("0.##", Inv); }

        public static string Distance(double ft)
        {
            double mm = Math.Abs(ft) * FtToMm;
            if (mm < 1000) return mm.ToString("0.000", Inv) + " mm";
            if (mm < 1000000) return (mm / 1000).ToString("0.000", Inv) + " m";
            return (mm / 1000000).ToString("0.0", Inv) + " km";
        }
    }
}
