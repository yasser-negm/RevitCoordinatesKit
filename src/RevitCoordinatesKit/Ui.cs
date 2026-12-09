// Revit Coordinates Kit - colours and small WPF building blocks shared by the windows, plus ribbon icons.
using System;
using System.IO;
using System.Reflection;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WD = System.Windows.Data;
using WI = System.Windows.Input;
using WM = System.Windows.Media;
using WMI = System.Windows.Media.Imaging;

namespace RevitCoordinatesKit
{
    static class Ui
    {
        public static readonly WM.Brush PageBg = B(255, 255, 255);
        public static readonly WM.Brush CardBg = B(248, 250, 252);
        public static readonly WM.Brush LineBrush = B(226, 232, 240);
        public static readonly WM.Brush TextBrush = B(15, 23, 42);
        public static readonly WM.Brush MutedBrush = B(100, 116, 139);
        public static readonly WM.Brush AccentBrush = B(37, 99, 235);
        public static readonly WM.Brush InfoBg = B(239, 246, 255);
        public static readonly WM.Brush InfoText = B(30, 64, 175);
        public static readonly WM.Brush ErrorText = B(185, 28, 28);
        public static readonly WM.Brush ErrorSoft = B(254, 226, 226);
        public static readonly WM.Brush WarnText = B(146, 64, 14);
        public static readonly WM.Brush WarnSoft = B(254, 243, 199);
        public static readonly WM.Brush OkText = B(21, 128, 61);
        public static readonly WM.Brush OkSoft = B(220, 252, 231);
        public static readonly WM.Brush GreySoft = B(241, 245, 249);

        static WM.SolidColorBrush B(byte r, byte g, byte b)
        {
            WM.SolidColorBrush x = new WM.SolidColorBrush(WM.Color.FromRgb(r, g, b));
            x.Freeze();
            return x;
        }

        // Common window setup: font, colours, crisp text, owned by Revit's main window
        public static void Setup(SW.Window w, string title, IntPtr owner)
        {
            w.Title = title;
            w.Background = PageBg;
            w.FontFamily = new WM.FontFamily("Segoe UI");
            w.FontSize = 13;
            w.Foreground = TextBrush;
            w.UseLayoutRounding = true;
            w.ShowInTaskbar = false;
            w.WindowStartupLocation = SW.WindowStartupLocation.CenterOwner;
            WM.TextOptions.SetTextFormattingMode(w, WM.TextFormattingMode.Display);
            if (owner != IntPtr.Zero) new SW.Interop.WindowInteropHelper(w).Owner = owner;
        }

        public static WC.TextBlock Heading(string text, double size)
        {
            return new WC.TextBlock { Text = text, FontSize = size, FontWeight = SW.FontWeights.SemiBold, TextWrapping = SW.TextWrapping.Wrap };
        }

        public static WC.TextBlock Muted(string text)
        {
            return new WC.TextBlock { Text = text, Foreground = MutedBrush, TextWrapping = SW.TextWrapping.Wrap };
        }

        public static WC.TextBlock Value(string text)
        {
            return new WC.TextBlock { Text = text, TextWrapping = SW.TextWrapping.Wrap, FontWeight = SW.FontWeights.SemiBold };
        }

        public static WC.Grid FormGrid(double labelWidth)
        {
            WC.Grid g = new WC.Grid();
            g.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(labelWidth) });
            g.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1, SW.GridUnitType.Star) });
            return g;
        }

        public static void AddRow(WC.Grid g, string label, SW.UIElement value)
        {
            WC.TextBlock l = new WC.TextBlock { Text = label, Foreground = MutedBrush, VerticalAlignment = SW.VerticalAlignment.Top, TextWrapping = SW.TextWrapping.Wrap };
            AddRow(g, l, value);
        }

        public static void AddRow(WC.Grid g, SW.FrameworkElement label, SW.UIElement value)
        {
            int row = g.RowDefinitions.Count;
            g.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
            label.Margin = new SW.Thickness(0, row == 0 ? 0 : 8, 12, 0);
            WC.Grid.SetRow(label, row); WC.Grid.SetColumn(label, 0);
            SW.FrameworkElement fe = value as SW.FrameworkElement;
            if (fe != null) fe.Margin = new SW.Thickness(0, row == 0 ? 0 : 8, 0, 0);
            WC.Grid.SetRow(value, row); WC.Grid.SetColumn(value, 1);
            g.Children.Add(label); g.Children.Add(value);
        }

        public static WC.StackPanel Stack(params SW.UIElement[] items)
        {
            WC.StackPanel p = new WC.StackPanel();
            foreach (SW.UIElement i in items) p.Children.Add(i);
            return p;
        }

        // A light card with a small caption
        public static WC.Border Card(string caption, SW.UIElement content)
        {
            WC.StackPanel inner = new WC.StackPanel();
            if (!string.IsNullOrEmpty(caption))
                inner.Children.Add(new WC.TextBlock
                {
                    Text = caption, FontSize = 11, FontWeight = SW.FontWeights.SemiBold, Foreground = MutedBrush,
                    Margin = new SW.Thickness(0, 0, 0, 10)
                });
            inner.Children.Add(content);
            return new WC.Border
            {
                Background = CardBg, BorderBrush = LineBrush, BorderThickness = new SW.Thickness(1),
                CornerRadius = new SW.CornerRadius(8), Padding = new SW.Thickness(16, 12, 16, 14),
                Margin = new SW.Thickness(0, 0, 0, 12), Child = inner
            };
        }

        public static WC.Border Badge(string text, WM.Brush bg, WM.Brush fg)
        {
            return new WC.Border
            {
                Background = bg, CornerRadius = new SW.CornerRadius(10), Padding = new SW.Thickness(9, 2, 9, 2),
                VerticalAlignment = SW.VerticalAlignment.Center,
                Child = new WC.TextBlock { Text = text, Foreground = fg, FontSize = 11.5, FontWeight = SW.FontWeights.SemiBold }
            };
        }

        public static WC.Button Button(string text, bool primary)
        {
            WC.Button b = new WC.Button
            {
                Content = text, MinWidth = 100, Height = 34, FontWeight = SW.FontWeights.SemiBold,
                Cursor = WI.Cursors.Hand, BorderThickness = new SW.Thickness(1), Padding = new SW.Thickness(16, 0, 16, 0),
                Foreground = primary ? WM.Brushes.White : TextBrush,
                Background = primary ? AccentBrush : WM.Brushes.White,
                BorderBrush = primary ? AccentBrush : LineBrush,
                Template = RoundTemplate()
            };
            return b;
        }

        static WC.ControlTemplate roundTemplate;
        static WC.ControlTemplate RoundTemplate()
        {
            if (roundTemplate != null) return roundTemplate;
            SW.FrameworkElementFactory bd = new SW.FrameworkElementFactory(typeof(WC.Border));
            bd.SetValue(WC.Border.CornerRadiusProperty, new SW.CornerRadius(6));
            bd.SetBinding(WC.Border.BackgroundProperty, Templated("Background"));
            bd.SetBinding(WC.Border.BorderBrushProperty, Templated("BorderBrush"));
            bd.SetBinding(WC.Border.BorderThicknessProperty, Templated("BorderThickness"));
            SW.FrameworkElementFactory cp = new SW.FrameworkElementFactory(typeof(WC.ContentPresenter));
            cp.SetValue(SW.FrameworkElement.HorizontalAlignmentProperty, SW.HorizontalAlignment.Center);
            cp.SetValue(SW.FrameworkElement.VerticalAlignmentProperty, SW.VerticalAlignment.Center);
            cp.SetBinding(SW.FrameworkElement.MarginProperty, Templated("Padding"));
            bd.AppendChild(cp);
            WC.ControlTemplate t = new WC.ControlTemplate(typeof(WC.Button)) { VisualTree = bd };
            SW.Trigger hover = new SW.Trigger { Property = SW.UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new SW.Setter(SW.UIElement.OpacityProperty, 0.88));
            SW.Trigger off = new SW.Trigger { Property = SW.UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new SW.Setter(SW.UIElement.OpacityProperty, 0.45));
            t.Triggers.Add(hover);
            t.Triggers.Add(off);
            roundTemplate = t;
            return t;
        }

        static WD.Binding Templated(string path)
        {
            return new WD.Binding(path) { RelativeSource = WD.RelativeSource.TemplatedParent };
        }

        // Ribbon icons are PNGs at 2x size with 192 dpi, so they stay sharp on high-DPI screens
        public static WMI.BitmapSource Icon(string name)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("RevitCoordinatesKit.Resources." + name + ".png"))
                {
                    if (s == null) return null;
                    WMI.PngBitmapDecoder dec = new WMI.PngBitmapDecoder(s, WMI.BitmapCreateOptions.PreservePixelFormat, WMI.BitmapCacheOption.OnLoad);
                    WMI.BitmapFrame f = dec.Frames[0];
                    f.Freeze();
                    return f;
                }
            }
            catch (Exception) { return null; }
        }
    }
}
