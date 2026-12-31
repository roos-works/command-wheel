using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace CommandWiel;

/// <summary>
/// Gedeelde, moderne vormgeving voor het instellingenvenster en de command-editor, met licht en donker thema.
/// Alle kleuren zijn wijzigbare brushes: bij een themawissel veranderen ze in alle open vensters tegelijk.
/// </summary>
internal static class Ui
{
    // Kleuren uit de huisstijl van Roos Works, gelijk aan die van Shutdown Timer en Share Manager.
    //    sleutel              licht      donker
    static readonly (string Key, string Light, string Dark)[] Palette =
    {
        ("Page",                "#F4F7FB", "#0E1726"),
        ("Side",                "#E6ECF5", "#17233A"),
        ("Card",                "#FFFFFF", "#17233A"),
        ("CardBorder",          "#C3CFE0", "#33466A"),
        ("Text",                "#0E1726", "#F4F7FB"),
        ("Muted",               "#4D5C76", "#A8B5CB"),
        ("Accent",              "#D81E46", "#FF4D6D"),
        ("AccentHover",         "#BC173B", "#FF6B86"),
        ("AccentPressed",       "#A01232", "#E83F5E"),
        ("OnAccent",            "#FFFFFF", "#0E1726"),
        ("Input",               "#FFFFFF", "#17233A"),
        ("InputBorder",         "#C3CFE0", "#33466A"),
        ("InputBorderHover",    "#8A9AB3", "#6C7FA3"),
        ("ButtonBg",            "#FFFFFF", "#17233A"),
        ("ButtonText",          "#0E1726", "#F4F7FB"),
        ("ButtonHover",         "#EAF0F8", "#1F2E4B"),
        ("ButtonPressed",       "#DCE5F1", "#28395A"),
        ("GhostText",           "#0E1726", "#F4F7FB"),
        ("GhostHover",          "#EAF0F8", "#1F2E4B"),
        ("GhostPressed",        "#DCE5F1", "#28395A"),
        ("Selected",            "#FBE4EA", "#33233B"),
        ("Highlight",           "#EAF0F8", "#1F2E4B"),
        ("RowHover",            "#D9E2EF", "#1F2E4B"),
        ("Warning",             "#855400", "#FFC24D"),
        ("WarningBg",           "#FFF3DC", "#352D22"),
        ("BadgeBg",             "#DCE5F1", "#1F2E4B"),
        ("DangerText",          "#B93A00", "#FF8A70"),
        ("DangerBorder",        "#E3B9A4", "#6B4038"),
        ("DangerHover",         "#FDEDE6", "#3A2626"),
        ("Track",               "#BCC9DC", "#33466A"),
        ("ScrollThumb",         "#BCC9DC", "#33466A"),
        ("Popup",               "#FFFFFF", "#17233A"),
        ("Info",                "#2563EB", "#7FB0FF"),
        ("Success",             "#12805A", "#3DDC97"),
        ("SuccessBg",           "#DDF3EA", "#17362F"),
    };

    static readonly Dictionary<string, SolidColorBrush> BrushMap = Create();

    static Dictionary<string, SolidColorBrush> Create()
    {
        var d = new Dictionary<string, SolidColorBrush>();
        foreach (var (key, light, _) in Palette) d[key] = new SolidColorBrush(Parse(light));
        return d;
    }

    static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static SolidColorBrush B(string key) => BrushMap[key];

    public static Brush Accent => B("Accent");
    public static Brush Page => B("Page");
    public static Brush Side => B("Side");
    public static Brush CardBg => B("Card");
    public static Brush CardBorder => B("CardBorder");
    public static Brush Text => B("Text");
    public static Brush Muted => B("Muted");
    public static Brush Warning => B("Warning");
    public static Brush WarningBg => B("WarningBg");
    public static Brush BadgeBg => B("BadgeBg");
    public static Brush Success => B("Success");
    public static Brush Popup => B("Popup");

    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New");
    public static readonly FontFamily IconFont = new("Segoe UI Emoji, Segoe UI Symbol");

    public static bool IsDark { get; private set; }

    public static void Install(Application app)
    {
        // Stijlen krijgen eigen brushes (die worden bevroren); de code gebruikt de wijzigbare BrushMap.
        foreach (var (key, brush) in BrushMap) app.Resources[key] = new SolidColorBrush(brush.Color);
        app.Resources["HeadingFont"] = Look.Heading;
        app.Resources["BodyFont"] = Look.Body;
        app.Resources["StrongFont"] = Look.Strong;
        var dict = (ResourceDictionary)XamlReader.Parse(Xaml);
        app.Resources.MergedDictionaries.Add(dict);
        app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(
            "<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' " + LookNs + ">" + RichTextBoxXaml + "</ResourceDictionary>"));
    }

    public static bool ResolveDark(UiTheme theme) => theme switch
    {
        UiTheme.Dark => true,
        UiTheme.Light => false,
        _ => SystemUsesDark(),
    };

    static bool SystemUsesDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    /// <summary>Wisselt live tussen licht en donker, in alle open vensters.</summary>
    public static void SetTheme(UiTheme theme)
    {
        IsDark = ResolveDark(theme);
        var app = Application.Current;
        foreach (var (key, light, dark) in Palette)
        {
            var color = Parse(IsDark ? dark : light);
            BrushMap[key].Color = color;
            if (app != null && app.Resources.Contains(key)) app.Resources[key] = new SolidColorBrush(color);
        }
        if (Application.Current != null)
            foreach (Window w in Application.Current.Windows) ApplyTitleBar(w);
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    static void ApplyTitleBar(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        int on = IsDark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref on, sizeof(int));
        // Windows 11: titelbalk en rand in de kleuren van de app. Windows 10 negeert dit.
        foreach (var (attribute, key) in new[] { (34, "CardBorder"), (35, "Page"), (36, "Text") })
        {
            var c = B(key).Color;
            int color = c.R | c.G << 8 | c.B << 16;
            DwmSetWindowAttribute(hwnd, attribute, ref color, sizeof(int));
        }
    }

    public static void StyleWindow(Window w)
    {
        w.FontFamily = Look.Body;
        w.FontSize = 13;
        w.Background = Page;
        w.Foreground = Text;
        w.UseLayoutRounding = true;
        w.SnapsToDevicePixels = true;
        w.SourceInitialized += (_, _) => ApplyTitleBar(w);
        KeepOnScreen(w);
        try { w.Icon = AppIcon.Wpf(); } catch { }
    }

    /// <summary>
    /// Zorgt dat een venster bij het openen helemaal op het scherm past, met de titelbalk in beeld. Past het niet (laptop, schaling),
    /// dan wordt het kleiner, zo nodig ook kleiner dan zijn minimumgrootte. Rekent in schermpixels, dus los van de schaal per scherm.
    /// </summary>
    static void KeepOnScreen(Window w)
    {
        w.Loaded += (_, _) =>
        {
            if (w.WindowStartupLocation == WindowStartupLocation.Manual) return; // plaatst zichzelf
            Fit();
            // Nog eens als alles klaar is: op een scherm met een andere schaal past WPF de grootte soms later nog aan.
            w.Dispatcher.InvokeAsync(Fit, System.Windows.Threading.DispatcherPriority.ContextIdle);
        };
        w.SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(w).Handle)?.AddHook(OnMessage);

        void Fit() => FitToScreen(w, center: w.WindowStartupLocation == WindowStartupLocation.CenterScreen);

        // "Verplaatsen" (taakbalk of Alt+spatie): staat de titelbalk buiten beeld, zet het venster dan eerst terug op het scherm.
        IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0112 /* WM_SYSCOMMAND */ && ((long)wParam & 0xFFF0) == 0xF010 /* SC_MOVE */ && w.WindowState == WindowState.Normal
                && Native.GetWindowRect(hwnd, out var r) && !TitleBarVisible(r)) FitToScreen(w, center: true);
            return IntPtr.Zero;
        }
    }

    static bool TitleBarVisible(Native.RECT r) => Screens.WorkAreas().Any(a =>
        r.Top >= a.Top && r.Top + 20 <= a.Bottom && Math.Min(r.Right, a.Right) - Math.Max(r.Left, a.Left) >= 150);

    static void FitToScreen(Window w, bool center)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (w.WindowState != WindowState.Normal || !Native.GetWindowRect(hwnd, out var r)) return;
        var middle = new Native.POINT { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 };
        var mi = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(Native.MonitorFromPoint(middle, Native.MONITOR_DEFAULTTONEAREST), ref mi)) return;
        var a = mi.rcWork;
        if (r.Left >= a.Left && r.Top >= a.Top && r.Right <= a.Right && r.Bottom <= a.Bottom) return;

        double scale = VisualTreeHelper.GetDpi(w).DpiScaleX;
        w.MinWidth = Math.Min(w.MinWidth, (a.Right - a.Left) / scale);
        w.MinHeight = Math.Min(w.MinHeight, (a.Bottom - a.Top) / scale);
        int width = Math.Min(r.Right - r.Left, a.Right - a.Left), height = Math.Min(r.Bottom - r.Top, a.Bottom - a.Top);
        int x = center ? a.Left + (a.Right - a.Left - width) / 2 : Math.Clamp(r.Left, a.Left, a.Right - width);
        int y = center ? a.Top + (a.Bottom - a.Top - height) / 2 : Math.Clamp(r.Top, a.Top, a.Bottom - height);
        Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }
    /// <summary>Opent het venster midden op het primaire scherm (CenterScreen kiest het scherm met de muis).</summary>
    public static void CenterOnPrimary(Window w)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = SystemParameters.WorkArea.Left; w.Top = SystemParameters.WorkArea.Top;
        w.SourceInitialized += (_, _) => Center();
        w.Loaded += (_, _) => Center(); // nu is ook de hoogte bekend

        void Center()
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (Screens.All().FirstOrDefault(s => s.Primary) is not { } screen) return;
            // Twee keer: bij een andere schaal verandert de grootte na de eerste verplaatsing.
            for (int i = 0; i < 2 && Native.GetWindowRect(hwnd, out var r); i++)
                Native.SetWindowPos(hwnd, IntPtr.Zero, screen.Center.X - (r.Right - r.Left) / 2, screen.Center.Y - (r.Bottom - r.Top) / 2,
                    r.Right - r.Left, r.Bottom - r.Top, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }
    }

    // ---- Bouwstenen --------------------------------------------------------

    public static Border Card(UIElement child, Thickness? margin = null) => new CutBorder
    {
        Background = CardBg,
        BorderBrush = CardBorder,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(9),
        Padding = new Thickness(18, 14, 18, 16),
        Margin = margin ?? new Thickness(0, 0, 0, 12),
        Child = child,
    };

    public static TextBlock CardTitle(string text) => new() { Text = text, FontFamily = Look.Heading, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };

    public static TextBlock Help(string text) => new()
    {
        Text = text, Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
    };

    /// <summary>Label links, control rechts, optioneel uitleg eronder.</summary>
    public static UIElement Row(string label, UIElement control, string? help = null, double labelWidth = 150)
    {
        var g = new Grid { Margin = new Thickness(0, 5, 0, 5) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var lbl = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, control is CheckBox ? 6 : 9, 8, 0), VerticalAlignment = VerticalAlignment.Top };
        g.Children.Add(lbl);
        UIElement right = control;
        if (help != null)
        {
            var sp = new StackPanel();
            sp.Children.Add(control);
            sp.Children.Add(Help(help));
            right = sp;
        }
        Grid.SetColumn(right, 1);
        g.Children.Add(right);
        return g;
    }

    /// <param name="icon">Voor een knop zonder tekst, zoals een pijltje.</param>
    public static Button Btn(string text, string style = "", string? icon = null)
    {
        var b = new Button { Content = icon == null ? text : new TextBlock { Text = icon, FontFamily = IconFont } };
        if (style.Length > 0) b.Style = (Style)Application.Current.FindResource(style);
        return b;
    }

    /// <summary>Melding midden in het venster die invloeit, even blijft staan en weer uitvloeit. Blokkeert geen klikken.</summary>
    public static void ShowToast(Grid root, string text)
    {
        foreach (var old in root.Children.OfType<Grid>().Where(g => (g.Tag as string) == "toast").ToList()) root.Children.Remove(old);

        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = Success, Margin = new Thickness(0, 0, 14, 0),
            Child = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M0,6 L5,11 L14,0"), Stroke = CardBg, StrokeThickness = 3,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        });
        content.Children.Add(new TextBlock { Text = text, FontSize = 17, FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });

        var toast = new Grid
        {
            Tag = "toast", IsHitTestVisible = false, Opacity = 0,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        // Schaduw op een aparte laag, anders wordt de tekst wazig.
        toast.Children.Add(new Border
        {
            Background = Popup, CornerRadius = new CornerRadius(14),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 32, ShadowDepth = 6, Opacity = 0.35 },
        });
        toast.Children.Add(new Border
        {
            Background = Popup, BorderBrush = Success, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(14),
            Padding = new Thickness(26, 20, 30, 20), Child = content,
        });
        Grid.SetRowSpan(toast, Math.Max(1, root.RowDefinitions.Count));
        Panel.SetZIndex(toast, 1000);
        root.Children.Add(toast);

        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.25)), new QuadraticEase()));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.25))));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.9)), new QuadraticEase()));
        fade.Completed += (_, _) => root.Children.Remove(toast);
        toast.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>Voettekst met naamsvermelding onder een venster, eventueel met een regel links daarvan.</summary>
    public static UIElement WithCredit(UIElement footer, TextBlock? left = null)
    {
        if (footer is FrameworkElement fe) fe.Margin = new Thickness(fe.Margin.Left, fe.Margin.Top, fe.Margin.Right, 6);
        var sp = new StackPanel();
        sp.Children.Add(footer);
        var credit = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12), FontSize = 11.5, Foreground = Muted };
        credit.Inlines.Add(new System.Windows.Documents.Run("Created by "));
        credit.Inlines.Add(new System.Windows.Documents.Run("Roos Works") { FontFamily = Look.Strong, FontWeight = FontWeights.SemiBold });
        var line = new Grid();
        line.Children.Add(credit);
        if (left != null)
        {
            left.HorizontalAlignment = HorizontalAlignment.Left;
            left.Margin = new Thickness(24, 0, 0, 12);
            left.FontSize = 11.5;
            left.Foreground = Muted;
            line.Children.Add(left);
        }
        sp.Children.Add(line);
        return sp;
    }

    public static UIElement PageHeader(string title, string subtitle)
    {
        var sp = new StackPanel { Margin = new Thickness(24, 18, 24, 12) };
        sp.Children.Add(new TextBlock { Text = title, FontFamily = Look.Heading, FontSize = 24, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = subtitle, Foreground = Muted, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
        return sp;
    }

    // ---- Stijlen (kleuren via DynamicResource, zodat een themawissel overal doorwerkt) --

    static string ButtonStyle(string key, string bg, string fg, string border, string hover, string pressed, string weight = "Normal",
        bool greyWhenDisabled = false, string font = "BodyFont") => $@"
  <Style x:Key='{key}' TargetType='Button'>
    <Setter Property='Background' Value='{{DynamicResource {bg}}}'/>
    <Setter Property='Foreground' Value='{{DynamicResource {fg}}}'/>
    <Setter Property='BorderBrush' Value='{{DynamicResource {border}}}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='FontFamily' Value='{{DynamicResource {font}}}'/>
    <Setter Property='FontWeight' Value='{weight}'/>
    <Setter Property='FontSize' Value='{(font == "HeadingFont" ? 14 : 13)}'/>
    <Setter Property='Padding' Value='16,7'/>
    <Setter Property='MinHeight' Value='36'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{{x:Null}}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <l:CutBorder x:Name='b' Background='{{TemplateBinding Background}}' BorderBrush='{{TemplateBinding BorderBrush}}'
                  BorderThickness='{{TemplateBinding BorderThickness}}' CornerRadius='7' Padding='{{TemplateBinding Padding}}' SnapsToDevicePixels='True'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='True'/>
          </l:CutBorder>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{{DynamicResource {hover}}}'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Background' Value='{{DynamicResource {pressed}}}'/></Trigger>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{{DynamicResource Accent}}'/></Trigger>
            {(greyWhenDisabled
                ? "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Background' Value='{DynamicResource Track}'/><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Track}'/><Setter Property='Foreground' Value='{DynamicResource Muted}'/><Setter Property='Cursor' Value='Arrow'/></Trigger>"
                : "<Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>")}
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>";

    static string ScrollBarTemplate(bool vertical) => $@"
        <ControlTemplate TargetType='ScrollBar'>
          <Track x:Name='PART_Track' IsDirectionReversed='{(vertical ? "True" : "False")}'>
            <Track.DecreaseRepeatButton><RepeatButton Command='{{x:Static ScrollBar.{(vertical ? "PageUpCommand" : "PageLeftCommand")}}}' Style='{{StaticResource InvisibleRepeat}}'/></Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton><RepeatButton Command='{{x:Static ScrollBar.{(vertical ? "PageDownCommand" : "PageRightCommand")}}}' Style='{{StaticResource InvisibleRepeat}}'/></Track.IncreaseRepeatButton>
            <Track.Thumb>
              <Thumb>
                <Thumb.Template>
                  <ControlTemplate TargetType='Thumb'>
                    <l:CutBorder x:Name='t' CornerRadius='4' Background='{{DynamicResource ScrollThumb}}' Margin='2'/>
                    <ControlTemplate.Triggers>
                      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Background' Value='{{DynamicResource Muted}}'/></Trigger>
                    </ControlTemplate.Triggers>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
          </Track>
        </ControlTemplate>";

    static readonly string LookNs = $"xmlns:l='clr-namespace:CommandWiel;assembly={typeof(CutBorder).Assembly.GetName().Name}'";

    const string CheckBoxXaml = @"
  <Style TargetType='CheckBox'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Margin' Value='0,4'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='CheckBox'>
          <Grid Background='Transparent'>
            <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>
            <l:CutBorder x:Name='box' Width='36' Height='19' CornerRadius='6' BorderThickness='1' BorderBrush='{DynamicResource Muted}' Background='{DynamicResource Input}' VerticalAlignment='Top' Margin='0,0,0,0'>
              <l:CutBorder x:Name='mark' Width='11' Height='11' CornerRadius='4' Margin='3,0' HorizontalAlignment='Left' VerticalAlignment='Center' Background='{DynamicResource Muted}'/>
            </l:CutBorder>
            <ContentPresenter Grid.Column='1' Margin='10,0,0,0' VerticalAlignment='Center' RecognizesAccessKey='True'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='box' Property='Background' Value='{DynamicResource Accent}'/>
              <Setter TargetName='box' Property='BorderBrush' Value='{DynamicResource Accent}'/>
              <Setter TargetName='mark' Property='Background' Value='{DynamicResource OnAccent}'/>
              <Setter TargetName='mark' Property='HorizontalAlignment' Value='Right'/>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>";

    /// <summary>Zelfde schakelaar, maar rood: voor riskante opties.</summary>
    static readonly string DangerCheckXaml = CheckBoxXaml
        .Replace("<Style TargetType='CheckBox'>", "<Style x:Key='DangerCheck' TargetType='CheckBox'>")
        .Replace("{DynamicResource Accent}", "{DynamicResource DangerText}")
        .Replace("{DynamicResource Muted}", "{DynamicResource DangerText}");

    /// <summary>Tekstvak met opmaak: ziet eruit als een gewoon tekstvak.</summary>
    static string RichTextBoxXaml
    {
        get
        {
            int from = Xaml.IndexOf("<Style TargetType='TextBox'>", StringComparison.Ordinal);
            const string end = "</Style>";
            return Xaml[from..(Xaml.IndexOf(end, from, StringComparison.Ordinal) + end.Length)].Replace("TargetType='TextBox'", "TargetType='RichTextBox'")
                .Replace("Property='VerticalContentAlignment' Value='Center'", "Property='VerticalContentAlignment' Value='Stretch'");
        }
    }

    static readonly string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' " + LookNs + @">
" + ButtonStyle("Secondary", "ButtonBg", "ButtonText", "InputBorder", "ButtonHover", "ButtonPressed", "SemiBold", font: "HeadingFont")
  + ButtonStyle("Primary", "Accent", "OnAccent", "Accent", "AccentHover", "AccentPressed", "SemiBold", greyWhenDisabled: true, font: "HeadingFont")
  + ButtonStyle("Danger", "ButtonBg", "DangerText", "DangerBorder", "DangerHover", "DangerHover", "SemiBold", font: "HeadingFont")
  + ButtonStyle("Ghost", "Transparent", "GhostText", "Transparent", "GhostHover", "GhostPressed")
  + @"
" + ButtonStyle("Picker", "Input", "Text", "InputBorder", "Input", "Input").Replace("HorizontalAlignment='Center'", "HorizontalAlignment='Stretch'").Replace("'16,7'", "'10,5'") + @"
" + ButtonStyle("Tile", "Input", "Text", "InputBorder", "Highlight", "Selected").Replace("HorizontalAlignment='Center'", "HorizontalAlignment='Stretch'").Replace("'16,7'", "'16,10'").Replace("CornerRadius='7'", "CornerRadius='9'")
    .Replace("<Trigger Property='IsMouseOver' Value='True'>", "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/>") + @"
  <Style x:Key='PickerItem' TargetType='ListBoxItem'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ListBoxItem'>
          <l:CutBorder x:Name='b' Background='Transparent' CornerRadius='5' Padding='8,5' Margin='4,1'><ContentPresenter/></l:CutBorder>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Highlight}'/></Trigger>
            <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Selected}'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <SolidColorBrush x:Key='Transparent' Color='Transparent'/>
  <Style TargetType='Button' BasedOn='{StaticResource Secondary}'/>

  <Style x:Key='InvisibleRepeat' TargetType='RepeatButton'>
    <Setter Property='Focusable' Value='False'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='10'/>
    <Setter Property='MinWidth' Value='10'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'><Setter.Value>" + ScrollBarTemplate(true) + @"</Setter.Value></Setter>
    <Style.Triggers>
      <Trigger Property='Orientation' Value='Horizontal'>
        <Setter Property='Width' Value='Auto'/>
        <Setter Property='MinWidth' Value='0'/>
        <Setter Property='Height' Value='10'/>
        <Setter Property='MinHeight' Value='10'/>
        <Setter Property='Template'><Setter.Value>" + ScrollBarTemplate(false) + @"</Setter.Value></Setter>
      </Trigger>
    </Style.Triggers>
  </Style>

  <Style TargetType='TextBox'>
    <Setter Property='Padding' Value='7,5'/>
    <Setter Property='MinHeight' Value='36'/>
    <Setter Property='Background' Value='{DynamicResource Input}'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='CaretBrush' Value='{DynamicResource Text}'/>
    <Setter Property='SelectionBrush' Value='{DynamicResource Accent}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource InputBorder}'/>
    <Setter Property='VerticalContentAlignment' Value='Center'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TextBox'>
          <l:CutBorder x:Name='b' CornerRadius='7' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' SnapsToDevicePixels='True'>
            <ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>
          </l:CutBorder>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource InputBorderHover}'/></Trigger>
            <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/><Setter TargetName='b' Property='BorderThickness' Value='1.6'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='ComboBoxItem'>
    <Setter Property='Padding' Value='10,6'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ComboBoxItem'>
          <l:CutBorder x:Name='b' Background='Transparent' CornerRadius='5' Padding='{TemplateBinding Padding}' Margin='4,1'>
            <ContentPresenter/>
          </l:CutBorder>
          <ControlTemplate.Triggers>
            <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Highlight}'/></Trigger>
            <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Selected}'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='ComboBox'>
    <Setter Property='Padding' Value='10,6,30,6'/>
    <Setter Property='MinHeight' Value='36'/>
    <Setter Property='MaxDropDownHeight' Value='360'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ComboBox'>
          <Grid>
            <ToggleButton Focusable='False' ClickMode='Press'
                          IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
              <ToggleButton.Template>
                <ControlTemplate TargetType='ToggleButton'>
                  <l:CutBorder x:Name='b' Background='{DynamicResource Input}' BorderBrush='{DynamicResource InputBorder}' BorderThickness='1' CornerRadius='7' SnapsToDevicePixels='True'>
                    <Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0' Data='M0,0 L4.5,4.5 L9,0'
                          Stroke='{DynamicResource Muted}' StrokeThickness='1.6'/>
                  </l:CutBorder>
                  <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource InputBorderHover}'/></Trigger>
                    <Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible='False' Margin='{TemplateBinding Padding}' Content='{TemplateBinding SelectionBoxItem}'
                              ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' VerticalAlignment='Center' HorizontalAlignment='Left'/>
            <Popup x:Name='PART_Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True'
                   Focusable='False' PopupAnimation='Fade'>
              <l:CutBorder Margin='0,4,10,10' Background='{DynamicResource Popup}' BorderBrush='{DynamicResource InputBorder}' BorderThickness='1' CornerRadius='8'
                      MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='{TemplateBinding MaxDropDownHeight}'>
                <l:CutBorder.Effect><DropShadowEffect BlurRadius='14' ShadowDepth='3' Opacity='0.2'/></l:CutBorder.Effect>
                <ScrollViewer Margin='0,4' CanContentScroll='True' VerticalScrollBarVisibility='Auto'>
                  <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/>
                </ScrollViewer>
              </l:CutBorder>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

" + CheckBoxXaml + DangerCheckXaml + @"

  <Style x:Key='SliderTrackEmpty' TargetType='RepeatButton'>
    <Setter Property='Focusable' Value='False'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'>
      <Border Background='Transparent'><l:CutBorder Height='4' CornerRadius='2' Background='{DynamicResource Track}' VerticalAlignment='Center'/></Border>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='SliderTrackFill' TargetType='RepeatButton'>
    <Setter Property='Focusable' Value='False'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'>
      <Border Background='Transparent'><l:CutBorder Height='4' CornerRadius='2' Background='{DynamicResource Accent}' VerticalAlignment='Center'/></Border>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='Slider'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='IsMoveToPointEnabled' Value='True'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Slider'>
          <Track x:Name='PART_Track' Height='24'>
            <Track.DecreaseRepeatButton><RepeatButton Command='{x:Static Slider.DecreaseLarge}' Style='{StaticResource SliderTrackFill}'/></Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton><RepeatButton Command='{x:Static Slider.IncreaseLarge}' Style='{StaticResource SliderTrackEmpty}'/></Track.IncreaseRepeatButton>
            <Track.Thumb>
              <Thumb>
                <Thumb.Template>
                  <ControlTemplate TargetType='Thumb'>
                    <l:CutBorder x:Name='e' Width='17' Height='17' CornerRadius='5' Background='{DynamicResource Accent}' BorderBrush='{DynamicResource Accent}' BorderThickness='1'/>
                    <ControlTemplate.Triggers>
                      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='e' Property='Background' Value='{DynamicResource AccentHover}'/></Trigger>
                    </ControlTemplate.Triggers>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
          </Track>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='TreeView'>
    <Setter Property='BorderThickness' Value='0'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  </Style>

  <Style TargetType='TreeViewItem'>
    <Setter Property='IsExpanded' Value='False'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TreeViewItem'>
          <StackPanel>
            <l:CutBorder x:Name='bd' CornerRadius='7' Padding='4,6' Background='Transparent' Margin='0,1' Cursor='Hand'>
              <Grid>
                <Grid.ColumnDefinitions><ColumnDefinition Width='20'/><ColumnDefinition/></Grid.ColumnDefinitions>
                <ToggleButton x:Name='exp' ClickMode='Press' Focusable='False'
                              IsChecked='{Binding IsExpanded, RelativeSource={RelativeSource TemplatedParent}}'>
                  <ToggleButton.Template>
                    <ControlTemplate TargetType='ToggleButton'>
                      <Border Background='Transparent' Width='18' Height='18'>
                        <Path x:Name='arrow' Data='M2,0 L6,4 L2,8' Stroke='{DynamicResource Muted}' StrokeThickness='1.6'
                              HorizontalAlignment='Center' VerticalAlignment='Center' RenderTransformOrigin='0.5,0.5'/>
                      </Border>
                      <ControlTemplate.Triggers>
                        <Trigger Property='IsChecked' Value='True'>
                          <Setter TargetName='arrow' Property='RenderTransform'><Setter.Value><RotateTransform Angle='90'/></Setter.Value></Setter>
                        </Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </ToggleButton.Template>
                </ToggleButton>
                <ContentPresenter x:Name='PART_Header' Grid.Column='1' ContentSource='Header' VerticalAlignment='Center'/>
              </Grid>
            </l:CutBorder>
            <ItemsPresenter x:Name='items' Margin='18,0,0,0'/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property='HasItems' Value='False'><Setter TargetName='exp' Property='Visibility' Value='Hidden'/></Trigger>
            <Trigger Property='IsExpanded' Value='False'><Setter TargetName='items' Property='Visibility' Value='Collapsed'/></Trigger>
            <Trigger SourceName='bd' Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='{DynamicResource RowHover}'/></Trigger>
            <Trigger Property='IsSelected' Value='True'><Setter TargetName='bd' Property='Background' Value='{DynamicResource Selected}'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Opvallende tabbladen als knoppenbalk, voor de command-editor -->
  <Style x:Key='SegmentTabs' TargetType='TabControl'>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TabControl'>
          <DockPanel KeyboardNavigation.TabNavigation='Local'>
            <Border DockPanel.Dock='Top' Margin='-4,4,8,16'>
              <UniformGrid Rows='1' IsItemsHost='True' KeyboardNavigation.TabIndex='1'/>
            </Border>
            <ContentPresenter ContentSource='SelectedContent' KeyboardNavigation.TabIndex='2' KeyboardNavigation.TabNavigation='Local'/>
          </DockPanel>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key='SegmentTab' TargetType='TabItem'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TabItem'>
          <l:CutBorder x:Name='b' Background='{DynamicResource Input}' BorderBrush='{DynamicResource InputBorder}' BorderThickness='1' CornerRadius='8' Padding='6,10' Margin='4,0'>
            <ContentPresenter ContentSource='Header' HorizontalAlignment='Center'/>
          </l:CutBorder>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource ButtonHover}'/></Trigger>
            <Trigger Property='IsSelected' Value='True'>
              <Setter TargetName='b' Property='Background' Value='{DynamicResource Selected}'/>
              <Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/>
              <Setter TargetName='b' Property='BorderThickness' Value='1.5'/>
            </Trigger>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Text}'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='ToolTip'>
    <Setter Property='FontFamily' Value='{DynamicResource BodyFont}'/>
    <Setter Property='FontSize' Value='12.5'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='HasDropShadow' Value='False'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ToolTip'>
          <l:CutBorder CornerRadius='6' Background='{DynamicResource Popup}' BorderBrush='{DynamicResource InputBorder}' BorderThickness='1' Padding='10,6'>
            <ContentPresenter><ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='TextWrapping' Value='Wrap'/><Setter Property='MaxWidth' Value='340'/></Style></ContentPresenter.Resources></ContentPresenter>
          </l:CutBorder>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Menu van het systeemvak-icoon -->
  <Style TargetType='ContextMenu'>
    <Setter Property='FontFamily' Value='{DynamicResource BodyFont}'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='HasDropShadow' Value='False'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ContextMenu'>
          <l:CutBorder CornerRadius='8' Background='{DynamicResource Popup}' BorderBrush='{DynamicResource InputBorder}' BorderThickness='1'>
            <ItemsPresenter Margin='6' KeyboardNavigation.DirectionalNavigation='Cycle'/>
          </l:CutBorder>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='MenuItem'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='MenuItem'>
          <l:CutBorder x:Name='b' CornerRadius='5' Background='Transparent' MinWidth='210'>
            <ContentPresenter x:Name='c' ContentSource='Header' Margin='12,8'/>
          </l:CutBorder>
          <ControlTemplate.Triggers>
            <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource GhostHover}'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter TargetName='c' Property='Opacity' Value='.45'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key='{x:Static MenuItem.SeparatorStyleKey}' TargetType='Separator'>
    <Setter Property='Focusable' Value='False'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Separator'><Border Height='1' Margin='12,5' Background='{DynamicResource CardBorder}'/></ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
" + Look.Xaml + "</ResourceDictionary>";
}
