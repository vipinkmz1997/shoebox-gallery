using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Shoebox
{
    /// <summary>Two themes named after where photos get looked at: a darkroom with its red safelight, and a lightbox.</summary>
    static class T
    {
        public static bool Dark = true;
        public static Brush Bg, Panel, Raised, Line, Text, Dim, Accent, Hover, Star, Placeholder;
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI"), Display = new FontFamily("Segoe UI Variable Display, Segoe UI"), Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static readonly Typeface Face = new Typeface(Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Bold = new Typeface(Display, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), Icon = new Typeface(Icons, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        public static event Action Changed;
        public static Brush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }

        public static void Apply()
        {
            Dark = Lib.S.Theme == "dark" || (Lib.S.Theme != "light" && !SystemLight());
            string[] c = Dark
                ? new[] { "#141314", "#1B1A1B", "#272526", "#312F30", "#F3EFED", "#A19A98", "#FF6B4F", "#2B292A", "#FFC145", "#201E1F", "#454143" }
                : new[] { "#FAFBFC", "#EFF1F3", "#FFFFFF", "#D9DDE1", "#191B1D", "#5F666C", "#D8432A", "#E4E7EA", "#E09A00", "#E6E9EC", "#FFFFFF" };
            string[] n = { "Bg", "Panel", "Raised", "Line", "Text", "Dim", "Accent", "Hover", "Star", "Placeholder", "Segment" };
            var r = Application.Current.Resources; var b = new Brush[n.Length];
            for (int i = 0; i < n.Length; i++) r[n[i]] = b[i] = B(c[i]);
            Bg = b[0]; Panel = b[1]; Raised = b[2]; Line = b[3]; Text = b[4]; Dim = b[5]; Accent = b[6]; Hover = b[7]; Star = b[8]; Placeholder = b[9];
            if (Changed != null) Changed();
        }
        static bool SystemLight()
        {
            try { return (int)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) == 1; } catch { return false; }
        }
        public static void Styles()
        {
            var d = (ResourceDictionary)XamlReader.Parse(Xaml); Application.Current.Resources.MergedDictionaries.Add(d);
        }

        const string Xaml = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style x:Key='Focus'><Setter Property='Control.Template'><Setter.Value><ControlTemplate><Border BorderBrush='{DynamicResource Accent}' BorderThickness='2' CornerRadius='7' Margin='-1'/></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Btn' TargetType='Button'>
 <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='Transparent'/><Setter Property='Padding' Value='10,0'/><Setter Property='Height' Value='34'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='Cursor' Value='Arrow'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Grid><Border x:Name='h' CornerRadius='6' Background='{TemplateBinding Foreground}' Opacity='0'/><Border CornerRadius='6' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border></Grid>
 <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Opacity' Value='.1'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='h' Property='Opacity' Value='.18'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.38'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Primary' TargetType='Button' BasedOn='{StaticResource Btn}'><Setter Property='Background' Value='{DynamicResource Accent}'/><Setter Property='Foreground' Value='White'/><Setter Property='Padding' Value='18,0'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' CornerRadius='6' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='.88'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ToolTip'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='FontSize' Value='12'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'><Border Background='{DynamicResource Raised}' BorderBrush='{DynamicResource Line}' BorderThickness='1' CornerRadius='5' Padding='9,5'><ContentPresenter/></Border></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='Thumb' x:Key='SliderThumb'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Thumb'><Ellipse Width='14' Height='14' Fill='{DynamicResource Text}' Stroke='{DynamicResource Panel}' StrokeThickness='2'/></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='RepeatButton' x:Key='Blank'><Setter Property='Focusable' Value='False'/><Setter Property='IsTabStop' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='Slider'><Setter Property='IsMoveToPointEnabled' Value='True'/><Setter Property='Height' Value='22'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'><Grid Background='Transparent'><Border Height='3' CornerRadius='1.5' Background='{DynamicResource Line}' Margin='6,0'/><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource Blank}' Command='Slider.DecreaseLarge'/></Track.DecreaseRepeatButton><Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource Blank}' Command='Slider.IncreaseLarge'/></Track.IncreaseRepeatButton><Track.Thumb><Thumb Style='{StaticResource SliderThumb}'/></Track.Thumb></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource Blank}' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton><Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource Blank}' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Margin='3,0' CornerRadius='2' Background='{DynamicResource Dim}' Opacity='.55'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid></ControlTemplate></Setter.Value></Setter>
 <Style.Triggers><Trigger Property='Orientation' Value='Horizontal'><Setter Property='Height' Value='0'/><Setter Property='Width' Value='Auto'/></Trigger></Style.Triggers></Style>
<Style TargetType='TextBox'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='CaretBrush' Value='{DynamicResource Text}'/><Setter Property='SelectionBrush' Value='{DynamicResource Accent}'/><Setter Property='Background' Value='{DynamicResource Raised}'/><Setter Property='BorderBrush' Value='{DynamicResource Line}'/><Setter Property='Padding' Value='8,6'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'><Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='6'><ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='CheckBox'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><StackPanel Orientation='Horizontal' Background='Transparent'><Border x:Name='b' Width='18' Height='18' CornerRadius='4' BorderThickness='1.5' BorderBrush='{DynamicResource Dim}' VerticalAlignment='Center'><TextBlock x:Name='c' Text='&#xE73E;' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='11' Foreground='White' HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Hidden'/></Border><ContentPresenter Margin='10,0,0,0' VerticalAlignment='Center'/></StackPanel><ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='c' Property='Visibility' Value='Visible'/><Setter TargetName='b' Property='Background' Value='{DynamicResource Accent}'/><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ContextMenu'><Setter Property='FontFamily' Value='Segoe UI Variable Text, Segoe UI'/><Setter Property='FontSize' Value='13'/><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='HasDropShadow' Value='True'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'><Border Background='{DynamicResource Raised}' BorderBrush='{DynamicResource Line}' BorderThickness='1' CornerRadius='8' Padding='4' Margin='0,0,8,8'><StackPanel IsItemsHost='True'/></Border></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='MenuItem'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'><Border x:Name='b' CornerRadius='5' Padding='12,7' Background='Transparent'><Grid><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><ContentPresenter ContentSource='Header'/><TextBlock x:Name='k' Grid.Column='1' Margin='32,0,0,0' Text='{TemplateBinding InputGestureText}' Foreground='{DynamicResource Dim}'/><Popup x:Name='PART_Popup' AllowsTransparency='True' Placement='Right' HorizontalOffset='8' IsOpen='{Binding IsSubmenuOpen,RelativeSource={RelativeSource TemplatedParent}}'><Border Background='{DynamicResource Raised}' BorderBrush='{DynamicResource Line}' BorderThickness='1' CornerRadius='8' Padding='4'><StackPanel IsItemsHost='True'/></Border></Popup></Grid></Border><ControlTemplate.Triggers><Trigger Property='HasItems' Value='True'><Setter TargetName='k' Property='Text' Value='&#x203A;'/></Trigger><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Line}'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='{x:Type Separator}' x:Key='{x:Static MenuItem.SeparatorStyleKey}'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Separator'><Border Height='1' Background='{DynamicResource Line}' Margin='8,4'/></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ListBox'><Setter Property='Background' Value='Transparent'/><Setter Property='BorderThickness' Value='0'/><Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled'/><Setter Property='VirtualizingPanel.VirtualizationMode' Value='Recycling'/></Style>
<Style TargetType='ListBoxItem'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='IsEnabled' Value='{Binding Enabled}'/><Setter Property='AllowDrop' Value='True'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Border x:Name='b' CornerRadius='6' Margin='8,1,4,1' Background='Transparent'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Line}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<DataTemplate x:Key='Side'><DockPanel Height='{Binding Height}' LastChildFill='True'><TextBlock DockPanel.Dock='Right' Text='{Binding Count}' Foreground='{DynamicResource Dim}' FontSize='12' VerticalAlignment='Center' Margin='6,0,10,0'/><TextBlock Text='{Binding Glyph}' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='15' Width='38' TextAlignment='Center' VerticalAlignment='Center' Foreground='{DynamicResource Dim}' Visibility='{Binding GlyphVis}'/><TextBlock Text='{Binding Text}' FontSize='{Binding Size}' FontWeight='{Binding Weight}' TextTrimming='CharacterEllipsis' VerticalAlignment='{Binding VAlign}' Margin='{Binding Pad}'/></DockPanel></DataTemplate>
</ResourceDictionary>";
    }

    static class UI
    {
        public static TextBlock Icon(string g, double size) { return new TextBlock { Text = g, FontFamily = T.Icons, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; }
        public static Button Btn(string glyph, string text, string tip, Action go)
        {
            var b = new Button { Style = (Style)Application.Current.FindResource("Btn"), ToolTip = tip };
            System.Windows.Automation.AutomationProperties.SetName(b, text ?? tip);
            if (text == null) { b.Content = Icon(glyph, 16); b.Padding = new Thickness(0); b.Width = 38; }
            else
            {
                var s = new StackPanel { Orientation = Orientation.Horizontal }; if (glyph != null) { var i = Icon(glyph, 15); i.Margin = new Thickness(0, 0, 8, 0); s.Children.Add(i); }
                s.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }); b.Content = s;
            }
            if (go != null) b.Click += (a, e) => go(); return b;
        }
        public static Button Primary(string text, Action go) { var b = new Button { Style = (Style)Application.Current.FindResource("Primary"), Content = text, FontWeight = FontWeights.SemiBold }; b.Click += (a, e) => go(); return b; }
        public static TextBlock Text(string s, double size, bool dim) { var t = new TextBlock { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap }; t.SetResourceReference(TextBlock.ForegroundProperty, dim ? "Dim" : "Text"); return t; }
        public static MenuItem Item(string text, string key, Action go) { var m = new MenuItem { Header = text, InputGestureText = key ?? "" }; if (go != null) m.Click += (a, e) => { if (e.Source == m) go(); }; return m; }
        public static StackPanel Row(params UIElement[] c) { var s = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in c) s.Children.Add(x); return s; }
        /// <summary>A segmented choice. Returns the panel; calls pick with the chosen value.</summary>
        public static FrameworkElement Choice(string[] values, string[] labels, string current, Action<string> pick)
        {
            var box = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left }; box.SetResourceReference(Border.BackgroundProperty, "Hover");
            var row = new WrapPanel(); box.Child = row; Action<string> mark = null;
            for (int i = 0; i < values.Length; i++)
            {
                var v = values[i]; var b = Btn(null, labels[i], null, () => { mark(v); pick(v); }); b.Height = 28; b.Tag = v; row.Children.Add(b);
            }
            mark = v => { foreach (Button b in row.Children) { bool on = (string)b.Tag == v; b.SetResourceReference(Control.ForegroundProperty, on ? "Text" : "Dim"); if (on) b.SetResourceReference(Control.BackgroundProperty, "Segment"); else b.Background = Brushes.Transparent; } };
            mark(current); return box;
        }
        public static FormattedText Fmt(string s, Typeface f, double size, Brush b, double max)
        {
#pragma warning disable 618
            var t = new FormattedText(s, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, f, size, b);
#pragma warning restore 618
            if (max > 0) { t.MaxTextWidth = max; t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; } return t;
        }
        public static void Fade(UIElement e, double to, int ms)
        {
            if (!SystemParameters.ClientAreaAnimation) ms = 0;
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new QuadraticEase() });
        }
        public static double Dpi(Visual v) { var s = PresentationSource.FromVisual(v); return s == null || s.CompositionTarget == null ? 1 : s.CompositionTarget.TransformToDevice.M11; }
        public static void OpenUrl(string u) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u) { UseShellExecute = true }); } catch (Exception x) { Lib.Log(x); } }
    }

    /// <summary>Dialog shell in the app's own look.</summary>
    class Dlg : Window
    {
        protected readonly StackPanel Body = new StackPanel { Margin = new Thickness(24, 0, 24, 0) }; readonly StackPanel foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 20, 24, 24) };
        public Dlg(Window owner, string title, double width)
        {
            Owner = owner; Title = title; Width = width; SizeToContent = SizeToContent.Height; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = T.Font; FontSize = 13; UseLayoutRounding = true;
            SetResourceReference(BackgroundProperty, "Panel"); SetResourceReference(ForegroundProperty, "Text");
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(1), ResizeBorderThickness = new Thickness(0) });
            var t = new TextBlock { Text = title, FontFamily = T.Display, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(24, 20, 24, 14) };
            t.MouseLeftButtonDown += (a, b) => DragMove();
            Content = new StackPanel { Children = { t, Body, foot } };
            SourceInitialized += (a, b) => Native.Dress(this, T.Dark, false); PreviewKeyDown += (a, b) => { if (b.Key == Key.Escape) { b.Handled = true; Close(); } };
        }
        protected void Label(string s) { var t = UI.Text(s, 12, true); t.Margin = new Thickness(0, 14, 0, 6); Body.Children.Add(t); }
        protected void Foot(params UIElement[] c) { foreach (FrameworkElement x in c) { x.Margin = new Thickness(8, 0, 0, 0); foot.Children.Add(x); } }
        public static bool Ask(Window o, string title, string text, string yes)
        {
            bool ok = false; var d = new Dlg(o, title, 420); d.Body.Children.Add(UI.Text(text, 13, true)); var b = UI.Primary(yes, () => { ok = true; d.Close(); }); b.IsDefault = true; d.Foot(UI.Btn(null, "Cancel", null, d.Close), b); d.ShowDialog(); return ok;
        }
        public static string Prompt(Window o, string title, string value, string yes)
        {
            string r = null; var d = new Dlg(o, title, 420); var t = new TextBox { Text = value }; d.Body.Children.Add(t); var b = UI.Primary(yes, () => { if (t.Text.Trim() != "") { r = t.Text.Trim(); d.Close(); } }); b.IsDefault = true;
            d.Foot(UI.Btn(null, "Cancel", null, d.Close), b); d.Loaded += (a, e) => { t.Focus(); t.SelectAll(); }; d.ShowDialog(); return r;
        }
    }
}
