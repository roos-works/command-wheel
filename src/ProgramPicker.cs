using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CommandWiel;

/// <summary>Keuzelijst met zoekveld voor de geïnstalleerde programma's. Ziet er dicht uit als een gewone keuzelijst.</summary>
internal sealed class ProgramPicker : Button
{
    readonly Image _icon = Icon();
    readonly TextBlock _name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly Popup _popup;
    readonly TextBox _search = new() { Margin = new Thickness(8, 8, 8, 6) };
    readonly ListBox _list = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Height = 320, Margin = new Thickness(0, 0, 0, 6) };
    readonly TextBlock _empty = new() { Foreground = Ui.Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly string? _target;
    List<ProgramEntry>? _all;

    public event Action<ProgramEntry>? Picked;

    public ProgramPicker(string? target)
    {
        _target = target;
        Style = (Style)Application.Current.FindResource("Picker");
        System.Windows.Automation.AutomationProperties.SetName(this, L.T("Programma kiezen"));

        var face = new DockPanel();
        var arrow = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L4.5,4.5 L9,0"), Stroke = Ui.Muted, StrokeThickness = 1.6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0) };
        DockPanel.SetDock(arrow, Dock.Right);
        DockPanel.SetDock(_icon, Dock.Left);
        face.Children.Add(arrow);
        face.Children.Add(_icon);
        face.Children.Add(_name);
        Content = face;

        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        _list.ItemContainerStyle = (Style)Application.Current.FindResource("PickerItem");
        _list.ItemTemplate = RowTemplate();
        System.Windows.Automation.AutomationProperties.SetName(_search, L.T("Zoeken in programma's"));
        TextSearch.SetTextPath(_list, nameof(ProgramEntry.Name));

        var results = new Grid();
        results.Children.Add(_list);
        results.Children.Add(_empty);
        var panel = new DockPanel();
        DockPanel.SetDock(_search, Dock.Top);
        panel.Children.Add(_search);
        panel.Children.Add(results);
        _popup = new Popup
        {
            PlacementTarget = this, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade,
            Child = new CutBorder
            {
                Background = Ui.Popup, BorderBrush = Ui.CardBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 4, 12, 12),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.2 }, Child = panel,
            },
        };

        Click += (_, _) => Open();
        _search.TextChanged += (_, _) => Filter();
        _search.PreviewKeyDown += OnSearchKey;
        _list.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Pick(_list.SelectedItem as ProgramEntry); e.Handled = true; }
            else if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        };
        _list.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(_list, (DependencyObject)e.OriginalSource) is ListBoxItem { DataContext: ProgramEntry p }) Pick(p);
        };
        EventHandler<EventArgs> icons = (_, _) => Refresh();
        Loaded += (_, _) => { ProgramIcons.Loaded -= icons; ProgramIcons.Loaded += icons; Refresh(); };
        Unloaded += (_, _) => ProgramIcons.Loaded -= icons;
        Refresh();
        _ = LoadAsync();
    }

    static Image Icon()
    {
        var i = new Image { Width = 20, Height = 20, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
        return i;
    }

    /// <summary>Icoon en naam van een ProgramEntry. Zonder Target is er geen icoon en ook geen ruimte ervoor.</summary>
    internal static DataTemplate RowTemplate()
    {
        var row = new FrameworkElementFactory(typeof(DockPanel));
        var icon = new FrameworkElementFactory(typeof(Image), "icon");
        icon.SetBinding(Image.SourceProperty, new Binding(nameof(ProgramEntry.Icon)));
        icon.SetValue(WidthProperty, 20.0);
        icon.SetValue(HeightProperty, 20.0);
        icon.SetValue(MarginProperty, new Thickness(0, 0, 9, 0));
        icon.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.HighQuality);
        var name = new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty, new Binding(nameof(ProgramEntry.Name)));
        name.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        row.AppendChild(icon);
        row.AppendChild(name);
        var without = new DataTrigger { Binding = new Binding(nameof(ProgramEntry.Target)), Value = "" };
        without.Setters.Add(new Setter(VisibilityProperty, Visibility.Collapsed, "icon"));
        return new DataTemplate { VisualTree = row, Triggers = { without } };
    }

    async System.Threading.Tasks.Task LoadAsync()
    {
        _all = await Programs.LoadAsync();
        Refresh();
        Filter();
    }

    /// <summary>De gekozen naam en het icoon op de knop zelf.</summary>
    void Refresh()
    {
        bool chosen = !string.IsNullOrWhiteSpace(_target);
        string name = !chosen ? L.T("Kies een programma…") : Programs.Find(_target)?.Name ?? Programs.ShortName(_target);
        _name.Text = Programs.IsMissing(_target) ? name + L.T("  (niet gevonden)") : name;
        _name.Foreground = !chosen ? Ui.Muted : Programs.IsMissing(_target) ? Ui.Warning : Ui.Text;
        ToolTip = chosen ? Programs.IsStore(_target) ? null : Programs.Expand(_target!) : null;
        _icon.Source = ProgramIcons.Get(_target);
        _icon.Visibility = _icon.Source == null ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void Open()
    {
        ((FrameworkElement)_popup.Child).Width = Math.Max(300, ActualWidth + 12);
        _search.Text = "";
        Filter();
        _popup.IsOpen = true;
        Dispatcher.InvokeAsync(() => _search.Focus(), DispatcherPriority.Input);
    }

    internal void Close()
    {
        _popup.IsOpen = false;
        Focus();
    }

    void Filter()
    {
        var found = _all == null ? new() : Programs.Search(_all, _search.Text);
        _list.ItemsSource = found;
        _empty.Text = _all == null ? L.T("Programma's zoeken…") : found.Count == 0 ? L.T("Niets gevonden. Gebruik Bladeren…") : "";
        var select = _search.Text.Length == 0 ? found.Find(p => Programs.SameTarget(p.Target, _target)) : found.FirstOrDefault();
        _list.SelectedItem = select;
        if (select != null) _list.ScrollIntoView(select);
    }

    void OnSearchKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down or Key.Up:
                int n = _list.Items.Count;
                if (n > 0) _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, n - 1);
                if (_list.SelectedItem != null) _list.ScrollIntoView(_list.SelectedItem);
                break;
            case Key.Enter: Pick(_list.SelectedItem as ProgramEntry); break;
            case Key.Escape: Close(); break;
            default: return;
        }
        e.Handled = true;
    }

    void Pick(ProgramEntry? p)
    {
        if (p == null) return;
        Close();
        Picked?.Invoke(p);
    }

    // ---- Voor de --render ontwikkelmodus ----

    internal FrameworkElement List => (FrameworkElement)_popup.Child;
    internal bool IsOpen => _popup.IsOpen;
    internal int Search(string text) { _search.Text = text; return _list.Items.Count; }
    internal void PickSelected() => Pick(_list.SelectedItem as ProgramEntry);
}
