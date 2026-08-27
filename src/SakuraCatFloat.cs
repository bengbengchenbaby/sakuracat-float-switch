using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SakuraCatFloat
{
    public class AppMain : Application
    {
        [STAThread]
        public static void Main()
        {
            bool created;
            using (var mutex = new System.Threading.Mutex(true, "SakuraCatFloat.OneInstance", out created))
            {
                if (!created) return;
                var app = new AppMain();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.Run(new FloatWindow());
            }
        }
    }

    public class FloatWindow : Window
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "SakuraCatFloat";

        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly DispatcherTimer autoHideTimer = new DispatcherTimer();
        Border shell;
        Border glassOverlay;
        Border dockIndicator;
        Brush compactFloral;
        Brush expandedFloral;
        Grid panel;
        TextBlock dot;
        TextBlock nodeLabel;
        TextBlock stateLabel;
        TextBlock chevron;
        ToggleButton proxyToggle;
        ComboBox nodes;
        TextBlock message;
        CheckBox autoStart;
        bool expanded;
        bool refreshing;
        bool loadingNodes;
        bool latencyRefreshing;
        bool hasCollapsedPosition;
        bool manualDragging;
        Point dragStartCursor;
        double dragStartLeft;
        double dragStartTop;
        double collapsedTop;
        DockEdge dockEdge = DockEdge.None;
        string currentNode = "";
        int currentDelay = -1;
        DateTime lastLatencyRefresh = DateTime.MinValue;
        List<string> latencyCandidates = new List<string>();

        static readonly Color Ink = Color.FromRgb(32, 40, 39);
        static readonly Color Muted = Color.FromRgb(83, 96, 93);
        static readonly Color Mint = Color.FromRgb(99, 231, 185);
        static readonly Color Glass = Color.FromArgb(214, 250, 249, 246);
        const double DockThreshold = 8;
        const double DockRevealSize = 10;
        const int DockAnimationMilliseconds = 260;

        enum DockEdge { None, Left, Top, Right }

        public FloatWindow()
        {
            Title = "SakuraCat 悬浮开关";
            Width = 286;
            Height = 68;
            MinWidth = 286;
            MaxWidth = 286;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Left = SystemParameters.WorkArea.Right - Width - 24;
            Top = Math.Max(SystemParameters.WorkArea.Top + 80, SystemParameters.WorkArea.Bottom - 190);

            BuildUi();
            Loaded += async delegate { await RefreshAll(true); };
            timer.Interval = TimeSpan.FromSeconds(2.5);
            timer.Tick += async delegate { await RefreshAll(false); };
            timer.Start();
            autoHideTimer.Interval = TimeSpan.FromMilliseconds(650);
            autoHideTimer.Tick += delegate {
                autoHideTimer.Stop();
                if (dockEdge != DockEdge.None && !shell.IsMouseOver && (nodes == null || !nodes.IsDropDownOpen)) HideDocked(true);
            };
        }

        void BuildUi()
        {
            compactFloral = LoadEmbeddedFloral("SakuraFloralWide.png", Stretch.UniformToFill);
            expandedFloral = LoadEmbeddedFloral("SakuraFloralPortrait.png", Stretch.UniformToFill);
            shell = new Border {
                CornerRadius = new CornerRadius(22),
                Background = compactFloral,
                BorderBrush = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(0),
                Effect = null
            };

            var root = new StackPanel();
            var layers = new Grid();
            glassOverlay = new Border {
                CornerRadius = new CornerRadius(21),
                Background = new LinearGradientBrush(
                    Color.FromArgb(188, 255, 255, 255),
                    Color.FromArgb(146, 249, 247, 243),
                    90)
            };
            var contentLayer = new Border { Padding = new Thickness(12, 8, 10, 8), Child = root };
            dockIndicator = new Border {
                Background = new SolidColorBrush(Color.FromArgb(232, 244, 126, 165)),
                CornerRadius = new CornerRadius(3),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            layers.Children.Add(glassOverlay);
            layers.Children.Add(contentLayer);
            layers.Children.Add(dockIndicator);
            shell.Child = layers;
            Content = shell;
            SizeChanged += delegate {
                shell.Clip = new RectangleGeometry(new Rect(0, 0, shell.ActualWidth, shell.ActualHeight), 22, 22);
            };
            shell.MouseEnter += delegate {
                autoHideTimer.Stop();
                if (dockEdge != DockEdge.None) RevealDocked(true);
            };
            shell.MouseLeave += delegate {
                if (dockEdge != DockEdge.None) { autoHideTimer.Stop(); autoHideTimer.Start(); }
            };

            var top = new Grid { Height = 50, Cursor = Cursors.SizeAll, Background = Brushes.Transparent };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });

            var logo = new Border {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(34, 99, 231, 185)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 99, 231, 185)), BorderThickness = new Thickness(1)
            };
            dot = new TextBlock { Text = "●", FontSize = 12, Foreground = new SolidColorBrush(Muted), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            logo.Child = dot;
            Grid.SetColumn(logo, 0); top.Children.Add(logo);

            var textStack = new StackPanel { Margin = new Thickness(10, 4, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            nodeLabel = new TextBlock { Text = "正在连接…", Foreground = new SolidColorBrush(Ink), FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            stateLabel = new TextBlock { Text = "SakuraCat", Foreground = new SolidColorBrush(Muted), FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 10.5, Margin = new Thickness(0, 2, 0, 0) };
            textStack.Children.Add(nodeLabel); textStack.Children.Add(stateLabel);
            Grid.SetColumn(textStack, 1); top.Children.Add(textStack);

            proxyToggle = MakeSwitch();
            proxyToggle.ToolTip = "开启或关闭 Windows 系统代理";
            proxyToggle.Click += async delegate { await SetProxy(proxyToggle.IsChecked == true); };
            Grid.SetColumn(proxyToggle, 2); top.Children.Add(proxyToggle);

            var expandButton = new Button { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Padding = new Thickness(0), ToolTip = "展开节点面板" };
            chevron = new TextBlock { Text = "⌄", Foreground = new SolidColorBrush(Muted), FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            expandButton.Content = chevron;
            expandButton.Click += async delegate { TogglePanel(); if (expanded) await RefreshLatencyNodes(false); };
            Grid.SetColumn(expandButton, 3); top.Children.Add(expandButton);

            PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                var dragPoint = e.GetPosition(this);
                if (dragPoint.Y < 58 && dragPoint.X < 200) {
                    if (e.ClickCount == 2) OpenSakura();
                    else BeginManualDrag(e);
                }
            };
            MouseMove += delegate(object sender, MouseEventArgs e) { ContinueManualDrag(e); };
            MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) { EndManualDrag(e); };
            LostMouseCapture += delegate { CancelManualDrag(); };
            root.Children.Add(top);

            panel = BuildPanel();
            panel.Visibility = Visibility.Collapsed;
            root.Children.Add(panel);
        }

        Brush LoadEmbeddedFloral(string resourceName, Stretch stretch)
        {
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (stream == null) return new SolidColorBrush(Glass);
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    var brush = new ImageBrush(bitmap) {
                        Stretch = stretch,
                        AlignmentX = AlignmentX.Center,
                        AlignmentY = AlignmentY.Center,
                        Opacity = .82
                    };
                    brush.Freeze();
                    return brush;
                }
            }
            catch { return new SolidColorBrush(Glass); }
        }

        ToggleButton MakeSwitch()
        {
            var toggle = new ToggleButton { Width = 44, Height = 25, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            var template = new ControlTemplate(typeof(ToggleButton));
            var border = new FrameworkElementFactory(typeof(Border), "track");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
            border.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(68, 82, 80)));
            var grid = new FrameworkElementFactory(typeof(Grid));
            var knob = new FrameworkElementFactory(typeof(Border), "knob");
            knob.SetValue(WidthProperty, 19.0); knob.SetValue(HeightProperty, 19.0);
            knob.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            knob.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(245, 250, 249)));
            knob.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Left);
            knob.SetValue(MarginProperty, new Thickness(3, 0, 0, 0));
            grid.AppendChild(knob); border.AppendChild(grid); template.VisualTree = border;
            var checkedTrigger = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            checkedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Mint), "track"));
            checkedTrigger.Setters.Add(new Setter(HorizontalAlignmentProperty, HorizontalAlignment.Right, "knob"));
            checkedTrigger.Setters.Add(new Setter(MarginProperty, new Thickness(0, 0, 3, 0), "knob"));
            template.Triggers.Add(checkedTrigger);
            toggle.Template = template;
            return toggle;
        }

        Grid BuildPanel()
        {
            var grid = new Grid { Margin = new Thickness(4, 7, 4, 4) };
            for (int i = 0; i < 6; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var line = new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)), Margin = new Thickness(0, 0, 0, 14) };
            Grid.SetRow(line, 0); grid.Children.Add(line);

            var header = new Grid { Margin = new Thickness(2, 0, 2, 8) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = new TextBlock { Text = "节点切换", Foreground = new SolidColorBrush(Ink), FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 12, FontWeight = FontWeights.SemiBold };
            var exit = FlatButton("×", 28); exit.ToolTip = "退出悬浮开关"; exit.Click += delegate { Close(); };
            Grid.SetColumn(exit, 1); header.Children.Add(title); header.Children.Add(exit);
            Grid.SetRow(header, 1); grid.Children.Add(header);

            nodes = new ComboBox { Height = 36, MaxDropDownHeight = 280, Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(9, 4, 7, 4), FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 12, Background = Brushes.White, Foreground = new SolidColorBrush(Color.FromRgb(18, 24, 23)), BorderBrush = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), IsTextSearchEnabled = true };
            var nodeItemStyle = new Style(typeof(ComboBoxItem));
            nodeItemStyle.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(18, 24, 23))));
            nodeItemStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
            nodeItemStyle.Setters.Add(new Setter(Control.FontFamilyProperty, new FontFamily("Microsoft YaHei UI")));
            nodeItemStyle.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            nodeItemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
            nodes.ItemContainerStyle = nodeItemStyle;
            VirtualizingStackPanel.SetIsVirtualizing(nodes, true);
            nodes.SelectionChanged += async delegate {
                var option = nodes.SelectedItem as NodeOption;
                if (!loadingNodes && option != null && option.Name != currentNode) await SelectNode(option.Name);
            };
            Grid.SetRow(nodes, 2); grid.Children.Add(nodes);

            var actions = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var open = ActionButton("打开 SakuraCat"); open.Click += delegate { OpenSakura(); };
            var refresh = ActionButton("刷新延迟"); refresh.Click += async delegate { await RefreshAll(false); await RefreshLatencyNodes(true); };
            Grid.SetColumn(open, 0); Grid.SetColumn(refresh, 2); actions.Children.Add(open); actions.Children.Add(refresh);
            Grid.SetRow(actions, 3); grid.Children.Add(actions);

            autoStart = new CheckBox { Content = "随 Windows 启动", Foreground = new SolidColorBrush(Muted), FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 11, Margin = new Thickness(2, 3, 0, 8), IsChecked = IsAutoStartEnabled() };
            autoStart.Click += delegate { SetAutoStart(autoStart.IsChecked == true); };
            Grid.SetRow(autoStart, 4); grid.Children.Add(autoStart);

            message = new TextBlock { Text = "", Foreground = new SolidColorBrush(Muted), FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 0) };
            Grid.SetRow(message, 5); grid.Children.Add(message);
            return grid;
        }

        Button FlatButton(string text, double width)
        {
            return new Button { Content = text, Width = width, Height = 24, Foreground = new SolidColorBrush(Muted), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, FontSize = 15 };
        }

        Button ActionButton(string text)
        {
            return new Button { Content = text, Height = 34, Foreground = new SolidColorBrush(Ink), Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)), BorderBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)), BorderThickness = new Thickness(1), FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 11, Cursor = Cursors.Hand };
        }

        void TogglePanel()
        {
            bool willExpand = !expanded;
            if (willExpand)
            {
                collapsedTop = Top;
                hasCollapsedPosition = true;
            }
            expanded = willExpand;
            panel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            Height = expanded ? 266 : 68;
            shell.Background = expanded ? expandedFloral : compactFloral;
            chevron.Text = expanded ? "⌃" : "⌄";
            shell.CornerRadius = new CornerRadius(expanded ? 22 : 22);
            if (Top + Height > SystemParameters.WorkArea.Bottom) Top = SystemParameters.WorkArea.Bottom - Height - 16;
            if (!expanded && hasCollapsedPosition)
            {
                Top = collapsedTop;
                hasCollapsedPosition = false;
            }
        }

        void CollapsePanelForDock()
        {
            if (!expanded) return;
            expanded = false;
            panel.Visibility = Visibility.Collapsed;
            Height = 68;
            shell.Background = compactFloral;
            chevron.Text = "⌄";
            hasCollapsedPosition = false;
        }

        void EvaluateDockPosition()
        {
            var area = SystemParameters.WorkArea;
            ClampFullyVisible(area);
            if (Left <= area.Left + DockThreshold) Dock(DockEdge.Left);
            else if (Top <= area.Top + DockThreshold) Dock(DockEdge.Top);
            else if (Left + Width >= area.Right - DockThreshold) Dock(DockEdge.Right);
            else {
                dockEdge = DockEdge.None;
                autoHideTimer.Stop();
                StopPositionAnimations();
            }
        }

        void Dock(DockEdge edge)
        {
            autoHideTimer.Stop();
            StopPositionAnimations();
            CollapsePanelForDock();
            dockEdge = edge;
            RevealDocked(false);
        }

        void RevealDocked(bool animate)
        {
            if (dockEdge == DockEdge.None) return;
            HideDockIndicator();
            var area = SystemParameters.WorkArea;
            if (dockEdge == DockEdge.Left) MoveLeft(area.Left, animate, true);
            else if (dockEdge == DockEdge.Top) MoveTop(area.Top, animate, true);
            else if (dockEdge == DockEdge.Right) MoveLeft(area.Right - Width, animate, true);
        }

        void HideDocked(bool animate)
        {
            if (dockEdge == DockEdge.None) return;
            CollapsePanelForDock();
            ShowDockIndicator();
            var area = SystemParameters.WorkArea;
            if (dockEdge == DockEdge.Left) MoveLeft(area.Left - Width + DockRevealSize, animate, false);
            else if (dockEdge == DockEdge.Top) MoveTop(area.Top - Height + DockRevealSize, animate, false);
            else if (dockEdge == DockEdge.Right) MoveLeft(area.Right - DockRevealSize, animate, false);
        }

        void ShowDockIndicator()
        {
            if (dockIndicator == null || dockEdge == DockEdge.None) return;
            dockIndicator.Visibility = Visibility.Visible;
            if (dockEdge == DockEdge.Top)
            {
                dockIndicator.Width = 42;
                dockIndicator.Height = 4;
                dockIndicator.HorizontalAlignment = HorizontalAlignment.Center;
                dockIndicator.VerticalAlignment = VerticalAlignment.Bottom;
                dockIndicator.Margin = new Thickness(0, 0, 0, 2);
            }
            else
            {
                dockIndicator.Width = 4;
                dockIndicator.Height = 34;
                dockIndicator.VerticalAlignment = VerticalAlignment.Center;
                dockIndicator.HorizontalAlignment = dockEdge == DockEdge.Left
                    ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                dockIndicator.Margin = dockEdge == DockEdge.Left
                    ? new Thickness(0, 0, 2, 0) : new Thickness(2, 0, 0, 0);
            }
        }

        void HideDockIndicator()
        {
            if (dockIndicator != null) dockIndicator.Visibility = Visibility.Collapsed;
        }

        void BeginManualDrag(MouseButtonEventArgs e)
        {
            autoHideTimer.Stop();
            timer.Stop();
            StopPositionAnimations();
            if (dockEdge != DockEdge.None) RevealDocked(false);
            dragStartCursor = CursorPositionInDips();
            dragStartLeft = Left;
            dragStartTop = Top;
            manualDragging = true;
            Mouse.Capture(this, CaptureMode.SubTree);
            e.Handled = true;
        }

        void ContinueManualDrag(MouseEventArgs e)
        {
            if (!manualDragging) return;
            var cursor = CursorPositionInDips();
            var area = SystemParameters.WorkArea;
            double targetLeft = Math.Max(area.Left, Math.Min(dragStartLeft + cursor.X - dragStartCursor.X, area.Right - Width));
            double targetTop = Math.Max(area.Top, Math.Min(dragStartTop + cursor.Y - dragStartCursor.Y, area.Bottom - Height));
            if (Math.Abs(targetLeft - Left) < .1 && Math.Abs(targetTop - Top) < .1) return;
            MoveWindowAtomically(targetLeft, targetTop);
            e.Handled = true;
        }

        void EndManualDrag(MouseButtonEventArgs e)
        {
            if (!manualDragging) return;
            manualDragging = false;
            ReleaseMouseCapture();
            EvaluateDockPosition();
            timer.Start();
            e.Handled = true;
        }

        void CancelManualDrag()
        {
            if (!manualDragging) return;
            manualDragging = false;
            EvaluateDockPosition();
            timer.Start();
        }

        Point CursorPositionInDips()
        {
            NativePoint native;
            if (!GetCursorPos(out native)) return new Point(0, 0);
            var source = PresentationSource.FromVisual(this);
            if (source == null || source.CompositionTarget == null) return new Point(native.X, native.Y);
            return source.CompositionTarget.TransformFromDevice.Transform(new Point(native.X, native.Y));
        }

        void MoveWindowAtomically(double left, double top)
        {
            var source = PresentationSource.FromVisual(this);
            var devicePoint = source != null && source.CompositionTarget != null
                ? source.CompositionTarget.TransformToDevice.Transform(new Point(left, top))
                : new Point(left, top);
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowPos(handle, IntPtr.Zero, (int)Math.Round(devicePoint.X), (int)Math.Round(devicePoint.Y), 0, 0,
                SetWindowPosNoSize | SetWindowPosNoZOrder | SetWindowPosNoActivate);
        }

        void ClampFullyVisible(Rect area)
        {
            double targetLeft = Math.Max(area.Left, Math.Min(Left, area.Right - Width));
            double targetTop = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
            if (Math.Abs(targetLeft - Left) < .1 && Math.Abs(targetTop - Top) < .1) return;
            MoveWindowAtomically(targetLeft, targetTop);
        }

        void StopPositionAnimations()
        {
            double currentLeft = Left;
            double currentTop = Top;
            BeginAnimation(LeftProperty, null);
            BeginAnimation(TopProperty, null);
            Left = currentLeft;
            Top = currentTop;
        }

        void MoveLeft(double target, bool animate, bool revealing)
        {
            StopPositionAnimations();
            if (!animate) { Left = target; return; }
            AnimatePosition(LeftProperty, Left, target, revealing);
        }

        void MoveTop(double target, bool animate, bool revealing)
        {
            StopPositionAnimations();
            if (!animate) { Top = target; return; }
            AnimatePosition(TopProperty, Top, target, revealing);
        }

        void AnimatePosition(DependencyProperty property, double from, double target, bool revealing)
        {
            if (Math.Abs(from - target) < .1) return;
            var easing = new CubicEase {
                EasingMode = revealing ? EasingMode.EaseOut : EasingMode.EaseInOut
            };
            var animation = new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(DockAnimationMilliseconds)) {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            };
            animation.Completed += delegate {
                BeginAnimation(property, null);
                if (property == LeftProperty) Left = target;
                else Top = target;
            };
            BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        }

        async Task RefreshAll(bool refreshChoices)
        {
            if (refreshing) return;
            refreshing = true;
            try
            {
                bool enabled = IsProxyEnabled();
                proxyToggle.IsChecked = enabled;
                var data = await ApiGet("/proxies");
                if (data == null)
                {
                    nodeLabel.Text = enabled ? "SakuraCat 未运行" : "代理已关闭";
                    stateLabel.Text = enabled ? "请打开 SakuraCat" : "SakuraCat · 已暂停";
                    dot.Foreground = new SolidColorBrush(enabled ? Color.FromRgb(247, 184, 82) : Muted);
                    message.Text = enabled ? "系统代理已开，但本机节点服务没有响应。" : "点击开关即可恢复系统代理。";
                    return;
                }
                var proxies = data["proxies"] as IDictionary<string, object>;
                IDictionary<string, object> group = null;
                if (proxies != null && proxies.ContainsKey("GLOBAL")) group = proxies["GLOBAL"] as IDictionary<string, object>;
                if (group == null && proxies != null && proxies.ContainsKey("节点选择")) group = proxies["节点选择"] as IDictionary<string, object>;
                if (group != null)
                {
                    currentNode = Convert.ToString(group.ContainsKey("now") ? group["now"] : "");
                    nodeLabel.Text = CleanNode(currentNode) + (currentDelay > 0 ? " · " + currentDelay + " ms" : "");
                    var raw = group.ContainsKey("all") ? group["all"] as IEnumerable : null;
                    if (raw != null)
                    {
                        latencyCandidates = new List<string>();
                        foreach (var item in raw) {
                            var name = Convert.ToString(item);
                            if (name.Contains("美国") || name.Contains("新加坡")) latencyCandidates.Add(name);
                        }
                    }
                }
                stateLabel.Text = enabled ? "SakuraCat · 已连接" : "SakuraCat · 系统代理已关";
                dot.Foreground = new SolidColorBrush(enabled ? Mint : Muted);
                if (!expanded || lastLatencyRefresh == DateTime.MinValue)
                    message.Text = enabled ? "当前节点服务正常。双击胶囊可打开主程序。" : "节点服务在线，打开上方开关即可使用。";
                if ((refreshChoices || (expanded && !nodes.IsDropDownOpen && DateTime.Now - lastLatencyRefresh > TimeSpan.FromSeconds(30))) && !latencyRefreshing)
                    await RefreshLatencyNodes(refreshChoices);
            }
            catch (Exception ex) { message.Text = "刷新失败：" + ex.Message; }
            finally { refreshing = false; }
        }

        async Task SelectNode(string name)
        {
            message.Text = "正在切换…";
            var body = json.Serialize(new Dictionary<string, object> { { "name", name } });
            bool ok = await ApiPut("/proxies/GLOBAL", body);
            if (ok)
            {
                currentNode = name;
                var selected = nodes.SelectedItem as NodeOption;
                currentDelay = selected != null && selected.Name == name ? selected.Delay : -1;
                nodeLabel.Text = CleanNode(name) + (currentDelay > 0 ? " · " + currentDelay + " ms" : "");
                message.Text = "已切换到 " + CleanNode(name);
            }
            else message.Text = "切换失败，请打开 SakuraCat 后重试。";
        }

        async Task RefreshLatencyNodes(bool force)
        {
            if (latencyRefreshing || latencyCandidates.Count == 0) return;
            if (!force && nodes.IsDropDownOpen) return;
            if (!force && DateTime.Now - lastLatencyRefresh < TimeSpan.FromSeconds(8)) return;
            latencyRefreshing = true;
            var candidates = latencyCandidates.Distinct().ToList();
            message.Text = "正在测速 " + candidates.Count + " 个美国 / 新加坡节点…";
            try
            {
                var gate = new SemaphoreSlim(6);
                var tasks = candidates.Select(async delegate(string name) {
                    await gate.WaitAsync();
                    try
                    {
                        string path = "/proxies/" + Uri.EscapeDataString(name) + "/delay?timeout=3000&url=" + Uri.EscapeDataString("https://www.gstatic.com/generate_204");
                        var result = await ApiGet(path, 3700);
                        int delay = -1;
                        if (result != null && result.ContainsKey("delay")) Int32.TryParse(Convert.ToString(result["delay"]), out delay);
                        return new NodeOption { Name = name, Delay = delay };
                    }
                    finally { gate.Release(); }
                }).ToArray();
                var tested = await Task.WhenAll(tasks);
                var available = tested.Where(x => x.Delay > 0).OrderBy(x => x.Delay).ToList();
                string failoverMessage = null;
                var testedCurrent = tested.FirstOrDefault(x => x.Name == currentNode);
                if (testedCurrent != null && testedCurrent.Delay <= 0)
                {
                    string region = currentNode.Contains("美国") ? "美国" : (currentNode.Contains("新加坡") ? "新加坡" : null);
                    if (region != null)
                    {
                        var fallback = available.FirstOrDefault(x => x.Name.Contains(region) && x.Name != currentNode);
                        if (fallback != null)
                        {
                            string previous = currentNode;
                            var body = json.Serialize(new Dictionary<string, object> { { "name", fallback.Name } });
                            if (await ApiPut("/proxies/GLOBAL", body))
                            {
                                currentNode = fallback.Name;
                                currentDelay = fallback.Delay;
                                failoverMessage = CleanNode(previous) + " 已超时，已自动切换到 " + CleanNode(fallback.Name) + "（" + fallback.Delay + " ms）";
                            }
                            else failoverMessage = CleanNode(previous) + " 已超时，但自动切换失败，请打开 SakuraCat 检查。";
                        }
                        else failoverMessage = region + "地区当前没有测速成功的备用节点，已保持原节点。";
                    }
                }
                loadingNodes = true;
                nodes.ItemsSource = available;
                nodes.SelectedItem = available.FirstOrDefault(x => x.Name == currentNode);
                loadingNodes = false;
                var current = available.FirstOrDefault(x => x.Name == currentNode);
                currentDelay = current != null ? current.Delay : -1;
                nodeLabel.Text = CleanNode(currentNode) + (currentDelay > 0 ? " · " + currentDelay + " ms" : "");
                lastLatencyRefresh = DateTime.Now;
                message.Text = failoverMessage ?? (available.Count == 0
                    ? "没有测到可用节点；超时节点已隐藏，请稍后刷新。"
                    : "可用 " + available.Count + " / " + candidates.Count + "，已按延迟从低到高排列。");
            }
            catch (Exception ex) { message.Text = "测速失败：" + ex.Message; }
            finally { latencyRefreshing = false; }
        }

        async Task SetProxy(bool enabled)
        {
            if (enabled && !await IsApiAlive())
            {
                OpenSakura();
                for (int i = 0; i < 12 && !await IsApiAlive(); i++) await Task.Delay(350);
            }
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
                {
                    if (key == null) throw new InvalidOperationException("无法打开系统代理设置");
                    if (enabled) key.SetValue("ProxyServer", "127.0.0.1:" + ProxyPort(), RegistryValueKind.String);
                    key.SetValue("ProxyEnable", enabled ? 1 : 0, RegistryValueKind.DWord);
                }
                InternetSetOption(IntPtr.Zero, 39, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, 37, IntPtr.Zero, 0);
                message.Text = enabled ? "系统代理已开启。" : "系统代理已关闭，节点服务仍保留。";
                await RefreshAll(false);
            }
            catch (Exception ex)
            {
                proxyToggle.IsChecked = !enabled;
                message.Text = "开关失败：" + ex.Message;
            }
        }

        bool IsProxyEnabled()
        {
            try { using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings")) return Convert.ToInt32(key.GetValue("ProxyEnable", 0)) == 1; }
            catch { return false; }
        }

        string Controller()
        {
            var controller = HelperConfigValue("external-controller");
            if (!String.IsNullOrWhiteSpace(controller)) return "http://" + controller;
            return "http://127.0.0.1:39797";
        }

        int ProxyPort()
        {
            int port;
            if (Int32.TryParse(HelperConfigValue("mixed-port"), out port) && port > 0 && port < 65536) return port;
            return 7897;
        }

        string HelperConfigValue(string key)
        {
            try
            {
                var configFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "com.vortex.helper", "config.yaml");
                foreach (var line in File.ReadAllLines(configFile))
                {
                    var trimmed = line.TrimStart();
                    if (trimmed.StartsWith(key + ":")) return trimmed.Substring(key.Length + 1).Trim();
                }
            }
            catch { }
            return null;
        }

        async Task<IDictionary<string, object>> ApiGet(string path, int timeoutMs = 1200)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(Controller() + path);
                req.Timeout = timeoutMs; req.ReadWriteTimeout = timeoutMs; req.Proxy = null;
                var responseTask = req.GetResponseAsync();
                if (await Task.WhenAny(responseTask, Task.Delay(timeoutMs + 250)) != responseTask) { req.Abort(); return null; }
                using (var response = (HttpWebResponse)await responseTask)
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    return json.DeserializeObject(await reader.ReadToEndAsync()) as IDictionary<string, object>;
            }
            catch { return null; }
        }

        async Task<bool> ApiPut(string path, string body)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(Controller() + path);
                req.Method = "PUT"; req.ContentType = "application/json"; req.Timeout = 1800; req.ReadWriteTimeout = 1800; req.Proxy = null;
                var bytes = Encoding.UTF8.GetBytes(body); req.ContentLength = bytes.Length;
                using (var stream = await req.GetRequestStreamAsync()) await stream.WriteAsync(bytes, 0, bytes.Length);
                using (var response = (HttpWebResponse)await req.GetResponseAsync()) return (int)response.StatusCode < 300;
            }
            catch { return false; }
        }

        async Task<bool> IsApiAlive() { return await ApiGet("/version") != null; }

        void OpenSakura()
        {
            try
            {
                var sakuraExe = FindSakuraExe();
                if (String.IsNullOrWhiteSpace(sakuraExe)) { message.Text = "未找到 SakuraCat，请先安装并登录 SakuraCat。"; return; }
                Process.Start(new ProcessStartInfo { FileName = sakuraExe, UseShellExecute = true });
            }
            catch (Exception ex) { message.Text = "打开失败：" + ex.Message; }
        }

        string FindSakuraExe()
        {
            var candidates = new List<string> {
                @"D:\MAGIC\SakuraCat.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SakuraCat", "SakuraCat.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "SakuraCat", "SakuraCat.exe")
            };
            try
            {
                using (var uninstallRoot = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                {
                    if (uninstallRoot != null) foreach (var name in uninstallRoot.GetSubKeyNames())
                    using (var item = uninstallRoot.OpenSubKey(name))
                    {
                        var displayName = Convert.ToString(item.GetValue("DisplayName", ""));
                        if (!displayName.StartsWith("SakuraCat", StringComparison.OrdinalIgnoreCase)) continue;
                        var uninstall = Convert.ToString(item.GetValue("UninstallString", ""));
                        if (uninstall.StartsWith("\""))
                        {
                            int end = uninstall.IndexOf('"', 1);
                            if (end > 1) candidates.Add(Path.Combine(Path.GetDirectoryName(uninstall.Substring(1, end - 1)), "SakuraCat.exe"));
                        }
                    }
                }
            }
            catch { }
            return candidates.FirstOrDefault(File.Exists);
        }

        static string CleanNode(string name)
        {
            if (String.IsNullOrWhiteSpace(name)) return "未选择节点";
            return name.Replace("|", "  ");
        }

        class NodeOption
        {
            public string Name { get; set; }
            public int Delay { get; set; }
            public override string ToString() { return CleanNode(Name) + "   ·   " + Delay + " ms"; }
        }

        bool IsAutoStartEnabled()
        {
            try { using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key != null && key.GetValue(RunName) != null; }
            catch { return false; }
        }

        void SetAutoStart(bool enabled)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (enabled) key.SetValue(RunName, "\"" + Process.GetCurrentProcess().MainModule.FileName + "\"");
                    else key.DeleteValue(RunName, false);
                }
                message.Text = enabled ? "已设置为随 Windows 启动。" : "已取消随 Windows 启动。";
            }
            catch (Exception ex) { autoStart.IsChecked = !enabled; message.Text = "设置失败：" + ex.Message; }
        }

        [DllImport("wininet.dll")]
        static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        [StructLayout(LayoutKind.Sequential)]
        struct NativePoint { public int X; public int Y; }

        const uint SetWindowPosNoSize = 0x0001;
        const uint SetWindowPosNoZOrder = 0x0004;
        const uint SetWindowPosNoActivate = 0x0010;

        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out NativePoint point);

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    }
}
