// Revit Coordinates Kit - the UTM zone box in Set Datum: type a zone, or pick one from the list.
//
// The full list always stays. While you type, it scrolls to the zone you mean and highlights it ("37" is 37N, "37S" is
// south), and your text is left alone. Enter, Tab or a click fills in the full name, e.g. UTM84-37N.
//
// This is a text box with its own list because WPF's editable ComboBox rewrites the text whenever its selection changes.
// The keyboard focus stays in the text box all the time; the list only shows the highlight and takes clicks.
using System;
using System.Text.RegularExpressions;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WD = System.Windows.Data;
using WI = System.Windows.Input;
using WM = System.Windows.Media;

namespace RevitCoordinatesKit
{
    class ZoneBox : WC.Border
    {
        // The text changed, by typing or by picking
        public event Action TextChanged;

        readonly WC.TextBox box = new WC.TextBox();
        readonly WC.ListBox list = new WC.ListBox();
        readonly WC.Primitives.Popup popup = new WC.Primitives.Popup();
        bool filling;       // the text is being set from code, not typed
        SW.Window window;

        static readonly WM.Brush NormalLine = new WM.SolidColorBrush(WM.Color.FromRgb(172, 172, 172));

        public ZoneBox()
        {
            Height = 30;
            Background = WM.Brushes.White;
            BorderBrush = NormalLine;
            BorderThickness = new SW.Thickness(1);

            // 1N, 1S, 2N, 2S ... so north and south of a zone are next to each other (IndexOf relies on this order)
            for (int z = 1; z <= 60; z++) { list.Items.Add(ZoneName(z, true)); list.Items.Add(ZoneName(z, false)); }
            list.BorderThickness = new SW.Thickness(0);
            list.Focusable = false;
            list.ItemContainerStyle = ItemStyle();
            list.PreviewMouseLeftButtonUp += OnListClick;

            box.BorderThickness = new SW.Thickness(0);
            box.Background = WM.Brushes.Transparent;
            box.Padding = new SW.Thickness(5, 0, 5, 0);
            box.VerticalContentAlignment = SW.VerticalAlignment.Center;
            box.TextChanged += delegate { OnText(); };
            box.PreviewKeyDown += OnKey;
            box.GotKeyboardFocus += delegate { BorderBrush = Ui.AccentBrush; box.SelectAll(); };
            box.LostKeyboardFocus += delegate { BorderBrush = NormalLine; Commit(); };
            // The first click selects everything, so typing replaces the old zone; later clicks place the cursor as usual
            box.PreviewMouseLeftButtonDown += (s, e) => { if (!box.IsKeyboardFocusWithin) { box.Focus(); e.Handled = true; } };

            WC.Border arrow = new WC.Border { Width = 24, Background = WM.Brushes.Transparent };
            arrow.Child = new SW.Shapes.Path
            {
                Data = WM.Geometry.Parse("M 0 0 L 3.5 3.5 L 7 0"), Stroke = Ui.TextBrush, StrokeThickness = 1.2,
                HorizontalAlignment = SW.HorizontalAlignment.Center, VerticalAlignment = SW.VerticalAlignment.Center
            };
            arrow.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                bool open = popup.IsOpen;
                box.Focus();
                if (open) popup.IsOpen = false; else Open();
            };
            WC.DockPanel.SetDock(arrow, WC.Dock.Right);

            popup.PlacementTarget = this;
            popup.Placement = WC.Primitives.PlacementMode.Bottom;
            popup.StaysOpen = true;     // closed by this class: Enter, Tab, Esc, a click elsewhere, or leaving the window
            popup.Child = new WC.Border
            {
                Background = WM.Brushes.White, BorderBrush = NormalLine, BorderThickness = new SW.Thickness(1),
                Child = list, MaxHeight = 260
            };

            WC.DockPanel panel = new WC.DockPanel();
            panel.Children.Add(popup);
            panel.Children.Add(arrow);
            panel.Children.Add(box);
            Child = panel;

            IsEnabledChanged += delegate { Opacity = IsEnabled ? 1 : 0.5; if (!IsEnabled) popup.IsOpen = false; };
            Loaded += delegate
            {
                if (window != null) return;
                window = SW.Window.GetWindow(this);
                if (window == null) return;
                window.Deactivated += delegate { popup.IsOpen = false; };
                window.LocationChanged += delegate { popup.IsOpen = false; };
                window.PreviewMouseDown += delegate { if (popup.IsOpen && !IsMouseOver && !list.IsMouseOver) Commit(); };
            };
        }

        public string Text
        {
            get { return box.Text; }
            set { Fill(value ?? ""); }
        }

        // "37", "37n", "utm 37S", "zone 37" or "UTM84-37N". No letter means north.
        public static bool Parse(string text, out int zone, out bool north)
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

        static string ZoneName(int zone, bool north) { return "UTM84-" + zone + (north ? "N" : "S"); }

        // The list position of the zone in the text, or -1
        int IndexOfText()
        {
            int zone; bool north;
            return Parse(box.Text, out zone, out north) ? (zone - 1) * 2 + (north ? 0 : 1) : -1;
        }

        void Fill(string text)
        {
            filling = true;
            try { box.Text = text; box.SelectAll(); }
            finally { filling = false; }
        }

        void OnText()
        {
            list.SelectedIndex = IndexOfText();
            if (!filling && box.IsKeyboardFocusWithin)
            {
                if (box.Text.Trim().Length > 0) Open(); else popup.IsOpen = false;
            }
            if (TextChanged != null) TextChanged();
        }

        // Opens the list if needed and scrolls so the highlighted zone and its neighbours are visible
        void Open()
        {
            list.Width = Math.Max(0, ActualWidth - 2);
            list.SelectedIndex = IndexOfText();
            popup.IsOpen = true;
            if (list.SelectedIndex < 0) return;
            list.UpdateLayout();
            WC.ScrollViewer sv = FindScroll(list);
            if (sv != null) sv.ScrollToVerticalOffset(Math.Max(0, list.SelectedIndex - 2));   // the unit is items, not pixels
        }

        // Fills in the full name of the highlighted zone and closes the list. Text that isn't a zone stays as typed.
        void Commit()
        {
            popup.IsOpen = false;
            int i = IndexOfText();
            if (i >= 0 && box.Text != (string)list.Items[i]) Fill((string)list.Items[i]);
        }

        void OnKey(object sender, WI.KeyEventArgs e)
        {
            WI.Key key = e.Key == WI.Key.System ? e.SystemKey : e.Key;
            switch (key)
            {
                case WI.Key.Enter:
                    Commit();
                    box.SelectAll();
                    e.Handled = true;       // never reaches a button
                    break;
                case WI.Key.Tab:
                    Commit();               // not handled: the focus moves on as usual
                    break;
                case WI.Key.Escape:
                    if (popup.IsOpen) { popup.IsOpen = false; e.Handled = true; }   // a second Esc closes the window
                    break;
                case WI.Key.Down:
                case WI.Key.Up:
                    e.Handled = true;
                    if (!popup.IsOpen) { Open(); break; }
                    int i = list.SelectedIndex + (key == WI.Key.Down ? 1 : -1);
                    if (i < 0 || i >= list.Items.Count) break;
                    Fill((string)list.Items[i]);
                    list.ScrollIntoView(list.Items[i]);
                    break;
            }
        }

        void OnListClick(object sender, WI.MouseButtonEventArgs e)
        {
            WC.ListBoxItem item = WC.ItemsControl.ContainerFromElement(list, e.OriginalSource as SW.DependencyObject) as WC.ListBoxItem;
            if (item == null) return;       // the scroll bar
            Fill((string)item.Content);
            popup.IsOpen = false;
            box.Focus();
            e.Handled = true;
        }

        static WC.ScrollViewer FindScroll(SW.DependencyObject d)
        {
            for (int i = 0; i < WM.VisualTreeHelper.GetChildrenCount(d); i++)
            {
                SW.DependencyObject c = WM.VisualTreeHelper.GetChild(d, i);
                WC.ScrollViewer sv = c as WC.ScrollViewer ?? FindScroll(c);
                if (sv != null) return sv;
            }
            return null;
        }

        // Own look for the rows: the standard one is pale grey when the list doesn't have the keyboard focus
        static SW.Style ItemStyle()
        {
            SW.FrameworkElementFactory row = new SW.FrameworkElementFactory(typeof(WC.Border));
            row.SetBinding(WC.Border.BackgroundProperty, new WD.Binding("Background") { RelativeSource = WD.RelativeSource.TemplatedParent });
            row.SetValue(WC.Border.PaddingProperty, new SW.Thickness(8, 4, 8, 4));
            row.AppendChild(new SW.FrameworkElementFactory(typeof(WC.ContentPresenter)));

            SW.Style s = new SW.Style(typeof(WC.ListBoxItem));
            s.Setters.Add(new SW.Setter(WC.Control.TemplateProperty, new WC.ControlTemplate(typeof(WC.ListBoxItem)) { VisualTree = row }));
            s.Setters.Add(new SW.Setter(SW.UIElement.FocusableProperty, false));
            s.Setters.Add(new SW.Setter(WC.Control.BackgroundProperty, WM.Brushes.White));
            s.Setters.Add(new SW.Setter(WC.Control.ForegroundProperty, Ui.TextBrush));
            SW.Trigger hover = new SW.Trigger { Property = SW.UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new SW.Setter(WC.Control.BackgroundProperty, Ui.InfoBg));
            s.Triggers.Add(hover);
            SW.Trigger chosen = new SW.Trigger { Property = WC.ListBoxItem.IsSelectedProperty, Value = true };
            chosen.Setters.Add(new SW.Setter(WC.Control.BackgroundProperty, Ui.AccentBrush));
            chosen.Setters.Add(new SW.Setter(WC.Control.ForegroundProperty, WM.Brushes.White));
            s.Triggers.Add(chosen);
            return s;
        }
    }
}
