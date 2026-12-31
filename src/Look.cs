using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace CommandWiel;

/// <summary>
/// Kader met schuin afgesneden hoeken (45 graden), zoals in de andere apps van Roos Works. Verder een gewone Border;
/// CornerRadius is hier de lengte van de afgesneden hoek. Op een klein vierkant wordt het vanzelf een achthoek.
/// </summary>
public sealed class CutBorder : Border
{
    protected override void OnRender(DrawingContext dc)
    {
        double line = BorderBrush == null ? 0 : BorderThickness.Left, i = line / 2, w = ActualWidth - i, h = ActualHeight - i;
        if (w <= i || h <= i) return;
        double c = Math.Min(CornerRadius.TopLeft, Math.Min(w - i, h - i) * 0.293);
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(new Point(i + c, i), true, true);
            x.PolyLineTo(new Point[] { new(w - c, i), new(w, i + c), new(w, h - c), new(w - c, h), new(i + c, h), new(i, h - c), new(i, i + c) }, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(Background, line == 0 ? null : new Pen(BorderBrush, line) { LineJoin = PenLineJoin.Round }, g);
    }
}

/// <summary>Zet de naam van een lettertype om, ook van de lettertypes die in de app zitten.</summary>
internal sealed class FontConverter : IValueConverter
{
    public object Convert(object value, Type type, object parameter, CultureInfo culture) => Look.Font(value as string);
    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>De huisstijl van Roos Works voor vensters: lettertypes, lijniconen, het zijpaneel en de eigen titelbalk.</summary>
internal static class Look
{
    /// <summary>Lettertypes die in de app zitten (SIL Open Font License, zie Fonts).</summary>
    public static readonly string[] OwnFonts = { "Chakra Petch", "Inter" };

    static FontFamily Own(string name) => new(new Uri("pack://application:,,,/"), $"./Fonts/#{name}, Segoe UI");
    public static readonly FontFamily Heading = Own("Chakra Petch"), Body = Own("Inter");

    /// <summary>Halfvet. Windows vindt dit bestand niet via "Inter" en maakt de gewone letters dan zelf dikker, wat vlekkerig staat.</summary>
    public static readonly FontFamily Strong = Own("Inter SemiBold");

    public static FontFamily Font(string? name)
    {
        if (OwnFonts.FirstOrDefault(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase)) is { } own) return own == "Inter" ? Body : Heading;
        try { return new FontFamily(name); } catch { return new FontFamily("Segoe UI"); }
    }

    // Eén lijndikte, recht of onder 45 graden, 24 x 24.
    static readonly Dictionary<string, Geometry> Icons = new Dictionary<string, string>
    {
        ["Settings"] = "M3,7 H13 M17,7 H21 M3,17 H7 M11,17 H21 M13,5 H17 V9 H13 Z M7,15 H11 V19 H7 Z",
        ["Keyboard"] = "M5,5 H19 L22,8 V16 L19,19 H5 L2,16 V8 Z M6.5,10 H6.6 M10,10 H10.1 M14,10 H14.1 M17.5,10 H17.6 M8,15 H16",
        ["Wheel"] = "M8.3,3 H15.7 L21,8.3 V15.7 L15.7,21 H8.3 L3,15.7 V8.3 Z M10.3,8 H13.7 L16,10.3 V13.7 L13.7,16 H10.3 L8,13.7 V10.3 Z M12,3 V8 M12,16 V21 M3,12 H8 M16,12 H21",
        ["Display"] = "M5,4 H19 L21,6 V15 L19,17 H5 L3,15 V6 Z M12,17 V21 M8,21 H16",
        ["Paste"] = "M9,3 H15 V7 H9 Z M9,5 H7 L5,7 V19 L7,21 H17 L19,19 V7 L17,5 H15 M9,12 H15 M9,16 H15",
        ["Mouse"] = "M10,3 H14 L18,7 V17 L14,21 H10 L6,17 V7 Z M12,3 V10 M6,10 H18",
        ["News"] = "M12,3 V8 M12,16 V21 M3,12 H8 M16,12 H21 M6,6 L8.5,8.5 M15.5,15.5 L18,18 M18,6 L15.5,8.5 M8.5,15.5 L6,18",
        ["Guide"] = "M12,6 L9,4 H3 V19 H9 L12,21 L15,19 H21 V4 H15 Z M12,6 V21",
        ["Folder"] = "M3,6 L5,4 H9 L12,7 H19 L21,9 V18 L19,20 H5 L3,18 Z",
        ["Report"] = "M12,3.5 L21.5,20 H2.5 Z M12,9.5 V14 M12,17 V17.1",
        ["Minimise"] = "M0,5 H10",
        ["Maximise"] = "M2,0 H8 L10,2 V8 L8,10 H2 L0,8 V2 Z",
        ["Restore"] = "M1.5,3 H5.5 L7,4.5 V8.5 L5.5,10 H1.5 L0,8.5 V4.5 Z M3,0 H8.5 L10,1.5 V7",
        ["Close"] = "M0,0 L10,10 M10,0 L0,10",
    }.ToDictionary(p => p.Key, p => { var g = Geometry.Parse(p.Value); g.Freeze(); return g; });

    public static T Style<T>(this T e, string name) where T : FrameworkElement { e.Style = (Style)Application.Current.FindResource(name); return e; }

    /// <summary>Keuze in het zijpaneel.</summary>
    public static RadioButton Nav(string text, string icon) => Named(new RadioButton { Content = text, Tag = Icons[icon] }.Style("Nav"), text);

    /// <summary>Knop in het zijpaneel die een ander venster of een map opent.</summary>
    public static Button NavButton(string text, string icon, string? tip, Action run)
    {
        var b = Named(new Button { Content = text, Tag = Icons[icon], ToolTip = tip }.Style("NavButton"), text);
        b.Click += (_, _) => run();
        return b;
    }

    static T Named<T>(T e, string name) where T : DependencyObject { AutomationProperties.SetName(e, name); return e; }

    /// <summary>Naam van de app, linksboven in het zijpaneel.</summary>
    public static TextBlock AppName() => new() { Text = "Command Wheel", FontFamily = Heading, FontWeight = FontWeights.SemiBold, FontSize = 16, Margin = new Thickness(24, 18, 24, 18) };

    public static Border Line(double top, double bottom) => new() { Height = 1, Background = Ui.CardBorder, Margin = new Thickness(24, top, 24, bottom) };

    /// <summary>Donker vlak achter het voorbeeld van het wiel, in elk thema gelijk zodat elke wielstijl zichtbaar is.</summary>
    public static Border Stage() => new CutBorder
    {
        CornerRadius = new CornerRadius(12),
        Background = new LinearGradientBrush(Color.FromRgb(0x1F, 0x2E, 0x4B), Color.FromRgb(0x3D, 0x2A, 0x46), 35),
    };

    /// <summary>De printbaanlijnen onderaan het zijpaneel.</summary>
    public static Grid Traces()
    {
        var g = new Grid { Height = 66, ClipToBounds = true, IsHitTestVisible = false, Opacity = 0.8 };
        void Add(string data, string color, HorizontalAlignment side)
        {
            var p = new Path
            {
                Data = Geometry.Parse(data), Stroke = Ui.B(color), StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            };
            g.Children.Add(new Canvas { Width = 116, HorizontalAlignment = side, Children = { p } });
        }
        Add("M0,26 H36 L56,46 H92 A4,4 0 1 1 100,46 A4,4 0 1 1 92,46 M0,38 H31 L51,58 H76 A4,4 0 1 1 84,58 A4,4 0 1 1 76,58", "Track", HorizontalAlignment.Left);
        Add("M116,14 H68 L48,34 H26 A4,4 0 1 1 18,34 A4,4 0 1 1 26,34", "Track", HorizontalAlignment.Right);
        Add("M116,26 H73 L53,46 H40 A4,4 0 1 1 32,46 A4,4 0 1 1 40,46", "Success", HorizontalAlignment.Right);
        return g;
    }

    // ---- Eigen titelbalk ---------------------------------------------------------------------

    /// <summary>
    /// Haalt de titelbalk van Windows weg en zet de knoppen in het venster zelf. Verplaatsen, vastklikken, de sneltoetsen van Windows en het
    /// formaat wijzigen blijven gewoon werken. root = de inhoud van het venster; de bovenste 36 punten daarvan zijn de titelbalk.
    /// </summary>
    public static void OwnTitleBar(Window w, Grid root)
    {
        WindowChrome.SetWindowChrome(w, new WindowChrome
        {
            CaptionHeight = 36, GlassFrameThickness = new Thickness(0, 0, 0, 1), ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false,
        });
        Button Caption(string name, string icon, Action run)
        {
            var b = Named(new Button { Tag = Icons[icon], ToolTip = name }.Style("CaptionButton"), name);
            b.Click += (_, _) => run();
            return b;
        }
        var size = Caption(L.T("Maximaliseren"), "Maximise", () =>
        {
            if (w.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(w); else SystemCommands.MaximizeWindow(w);
        });
        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Children = { Caption(L.T("Minimaliseren"), "Minimise", () => SystemCommands.MinimizeWindow(w)), size, Caption(L.T("Sluiten"), "Close", w.Close) },
        };
        Grid.SetColumnSpan(bar, Math.Max(1, root.ColumnDefinitions.Count));
        Grid.SetRowSpan(bar, Math.Max(1, root.RowDefinitions.Count));
        Panel.SetZIndex(bar, 500);
        root.Children.Add(bar);

        // Een gemaximaliseerd venster steekt bij Windows rondom iets buiten het scherm: dat deel vrijhouden.
        void Update()
        {
            bool max = w.WindowState == WindowState.Maximized;
            size.Tag = Icons[max ? "Restore" : "Maximise"];
            size.ToolTip = max ? L.T("Vorig formaat") : L.T("Maximaliseren");
            AutomationProperties.SetName(size, (string)size.ToolTip);
            double edge = 0;
            var hwnd = new WindowInteropHelper(w).Handle;
            if (max && Native.GetWindowRect(hwnd, out var r))
            {
                var mi = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
                var middle = new Native.POINT { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 };
                if (Native.GetMonitorInfo(Native.MonitorFromPoint(middle, Native.MONITOR_DEFAULTTONEAREST), ref mi))
                    edge = Math.Max(0, mi.rcWork.Left - r.Left) / VisualTreeHelper.GetDpi(w).DpiScaleX;
            }
            root.Margin = new Thickness(edge);
        }
        w.StateChanged += (_, _) => Update();
        w.SizeChanged += (_, _) => { if (w.WindowState == WindowState.Maximized) Update(); };
    }

    // ---- Stijlen die alleen bij het zijpaneel en de titelbalk horen -----------------------------

    static string NavStyle(string key, string type, string selected) => $@"
  <Style x:Key='{key}' TargetType='{type}'>
    <Setter Property='Foreground' Value='{{DynamicResource Text}}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{{x:Null}}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{type}'>
          <Border x:Name='b' Background='Transparent' BorderBrush='Transparent' BorderThickness='1' MinHeight='38' Padding='13,6' Margin='10,0'>
            <DockPanel>
              <Viewbox Width='19' Height='19' VerticalAlignment='Center'>
                <Path Data='{{TemplateBinding Tag}}' Width='24' Height='24' Stroke='{{DynamicResource Text}}' StrokeThickness='1.8' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>
              </Viewbox>
              <ContentPresenter VerticalAlignment='Center' Margin='12,0,0,0'>
                <ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='TextWrapping' Value='Wrap'/></Style></ContentPresenter.Resources>
              </ContentPresenter>
            </DockPanel>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{{DynamicResource RowHover}}'/></Trigger>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{{DynamicResource Muted}}'/></Trigger>
            {selected}
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>";

    public static readonly string Xaml =
        NavStyle("Nav", "RadioButton", "<Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Page}'/><Setter Property='FontFamily' Value='{StaticResource StrongFont}'/><Setter Property='FontWeight' Value='SemiBold'/></Trigger>")
        + NavStyle("NavButton", "Button", "") + @"
  <Style x:Key='CaptionButton' TargetType='Button'>
    <Setter Property='Width' Value='46'/>
    <Setter Property='Height' Value='36'/>
    <Setter Property='Foreground' Value='{DynamicResource Muted}'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='IsTabStop' Value='False'/>
    <Setter Property='WindowChrome.IsHitTestVisibleInChrome' Value='True'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='b' Background='Transparent'>
            <Path Data='{TemplateBinding Tag}' Stroke='{TemplateBinding Foreground}' StrokeThickness='1.4' HorizontalAlignment='Center' VerticalAlignment='Center' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='b' Property='Background' Value='{DynamicResource Highlight}'/>
              <Setter Property='Foreground' Value='{DynamicResource Text}'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <!-- Bladzijden zonder tabbladen: je kiest ze in het zijpaneel -->
  <Style x:Key='Pages' TargetType='TabControl'>
    <Setter Property='Focusable' Value='False'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TabControl'>
          <Grid>
            <TabPanel IsItemsHost='True' Height='0' Opacity='0' IsHitTestVisible='False' VerticalAlignment='Top'/>
            <ContentPresenter ContentSource='SelectedContent' KeyboardNavigation.TabNavigation='Local'/>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key='PageItem' TargetType='TabItem'>
    <Setter Property='Focusable' Value='False'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TabItem'><Border/></ControlTemplate></Setter.Value></Setter>
  </Style>";
}
