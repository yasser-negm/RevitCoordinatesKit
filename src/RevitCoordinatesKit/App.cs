// Revit Coordinates Kit - add-in entry point: creates the ribbon buttons and moves them onto the Manage tab.
//
// Revit's API can only add panels to add-in tabs, so the panel is created on a "Coordinates Kit" tab first and then
// moved next to Manage > Project Location through the ribbon library (AdWindows). If that ever fails, the panel
// simply stays on its own tab.
using System;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.UI;
using AW = Autodesk.Windows;

namespace RevitCoordinatesKit
{
    public class App : IExternalApplication
    {
        internal const string TabName = "Coordinates Kit";
        internal const string PanelName = "Coordinates Kit";
        internal const string RepoUrl = "https://github.com/yasser-negm/RevitCoordinatesKit";

        static bool moved;

        public Result OnStartup(UIControlledApplication app)
        {
            try { app.CreateRibbonTab(TabName); } catch (Exception) { }   // already there
            RibbonPanel panel = app.CreateRibbonPanel(TabName, PanelName);
            string dll = Assembly.GetExecutingAssembly().Location;
            string version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
            ContextualHelp help = new ContextualHelp(ContextualHelpType.Url, RepoUrl);

            PushButtonData setDatum = new PushButtonData("RckSetDatum", "Set\nDatum", dll, typeof(SetDatumCommand).FullName)
            {
                ToolTip = "Give this model a map coordinate system (e.g. UTM84-37N), or change the one it has.",
                LongDescription =
                    "Pick a WGS 84 / UTM zone (latitude/longitude are calculated from the model's own shared coordinates) " +
                    "or copy the exact coordinate system from a linked or open model.\n\n" +
                    "Named locations, survey point, project base point and levels are checked afterwards; " +
                    "if anything moved, the change is rolled back. Shared coordinates are never reset.\n\n" +
                    "Revit Coordinates Kit " + version + "  ·  F1 opens the project page.",
                LargeImage = Ui.Icon("SetDatum32"),
                Image = Ui.Icon("SetDatum16")
            };
            setDatum.SetContextualHelp(help);

            PushButtonData report = new PushButtonData("RckReport", "Coordinates\nReport", dll, typeof(CoordinatesReportCommand).FullName)
            {
                ToolTip = "Read-only check of this model and every Revit link: why linking by shared coordinates works or not.",
                LongDescription =
                    "Shows the coordinate system, latitude/longitude, survey point, project base point and named locations, " +
                    "and for every Revit link: compatible or not, placed by shared coordinates or <Not Shared>, " +
                    "and how far it sits from its shared position.\n\nChanges nothing.\n\n" +
                    "Revit Coordinates Kit " + version + "  ·  F1 opens the project page.",
                LargeImage = Ui.Icon("Report32"),
                Image = Ui.Icon("Report16")
            };
            report.SetContextualHelp(help);

            panel.AddItem(setDatum);
            panel.AddItem(report);

            if (!MoveToManage())
                app.ControlledApplication.ApplicationInitialized += delegate { MoveToManage(); };
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication app) { return Result.Succeeded; }

        // Moves the panel from the add-in tab to Manage, right after Project Location. Returns true when done.
        static bool MoveToManage()
        {
            if (moved) return true;
            try
            {
                AW.RibbonControl ribbon = AW.ComponentManager.Ribbon;
                if (ribbon == null) return false;

                AW.RibbonTab own = null, manage = null;
                foreach (AW.RibbonTab t in ribbon.Tabs)
                {
                    if (t.Id == TabName) own = t;
                    else if (t.Id == "Manage" || (manage == null && t.Title == "Manage")) manage = t;
                }
                if (own == null || manage == null) return false;

                AW.RibbonPanel p = own.Panels.FirstOrDefault(x => x.Source != null && x.Source.Title == PanelName);
                if (p == null) return false;

                int at = -1;
                for (int i = 0; i < manage.Panels.Count; i++)
                {
                    AW.RibbonPanelSource src = manage.Panels[i].Source;
                    if (src == null) continue;
                    string id = src.Id ?? "", title = src.Title ?? "";
                    if (id.IndexOf("location", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        title.IndexOf("location", StringComparison.OrdinalIgnoreCase) >= 0)
                        at = i;
                }

                own.Panels.Remove(p);
                if (at >= 0) manage.Panels.Insert(at + 1, p);
                else manage.Panels.Add(p);
                own.IsVisible = false;
                moved = true;
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
