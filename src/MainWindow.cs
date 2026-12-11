using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ClaudeIPGuard
{
    public class MainWindow : Window
    {
        private enum PageKind
        {
            Hero = 0,
            Settings = 1,
            Logs = 2
        }

        private readonly GuardCoordinator _coordinator;
        private TrayManager _tray;
        private AlertPopupWindow _activePopup;
        private DispatcherTimer _processBadgeTimer;
        private bool _forceExit = false;
        private bool _suppressEvents = false;
        private PageKind _currentPage = PageKind.Hero;
        private bool _ipEditExpanded = false;

        // Top bar elements
        private StackPanel _brandLeftPanel;
        private StackPanel _subPageLeftPanel;
        private TextBlock _subPageTitleText;
        private Button _gearBtn;
        private Button _clearLogsTopBtn;

        // Three Switchable Pages
        private FrameworkElement _heroPage;
        private FrameworkElement _settingsPage;
        private FrameworkElement _logsPage;

        // Hero View elements
        private Ellipse _outerHaloRing;
        private Ellipse _middleHaloRing;
        private Border _heroSwitchCircle;
        private DropShadowEffect _heroCircleShadow;
        private ContentControl _heroIconHost;
        private TextBlock _heroStateTitle;
        private TextBlock _heroStateSubtitle;

        // IP Capsule Card elements (Display vs Inline Edit)
        private Grid _ipDisplayView;
        private StackPanel _ipEditView;
        private TextBlock _liveIpTitleLabel;
        private TextBlock _liveIpValueText;
        private Border _liveLocBadge;
        private TextBlock _liveLocText;
        private Button _refreshMiniBtn;
        private RotateTransform _refreshSpinTransform;
        private FrameworkElement _refreshIconElement;
        private Button _modeEditChipBtn;
        private TextBlock _modeEditChipLabel;

        private WarmPillSelector _inlineSourceSelector;
        private Border _inlineAutoPreviewBox;
        private TextBlock _inlineDetectedIpText;
        private Border _inlineDetectedLocBadge;
        private TextBlock _inlineDetectedLocText;
        private TextBlock _inlineDetectedRouteText;
        private StackPanel _inlineManualGroup;
        private TextBlock _inlineManualHintLabel;
        private Border _inlineInputWrap;
        private TextBox _inlineTargetInputBox;
        private Button _detectProxyBtn;
        private Button _doneEditBtn;
        private ProbeResult _stagedAutoProbe;
        private bool _isDetectingInline = false;

        // Bottom Safe Launch Button
        private Button _safeLaunchBtn;
        private Ellipse _claudeLiveDot;
        private TextBlock _safeLaunchLabel;

        // Settings View elements (Clean switches)
        private WarmPillSelector _strictnessSelector;
        private ClaudeToggleSwitch _customProxySwitch;
        private Border _customProxyInputWrap;
        private TextBox _customProxyBox;
        private ClaudeToggleSwitch _moeThemeSwitch;
        private ClaudeToggleSwitch _splashSwitch;
        private ClaudeToggleSwitch _soundSwitch;
        private ClaudeToggleSwitch _autoBootSwitch;
        private TextBlock _logsEntryCountText;

        // Moe Theme backdrop elements
        private Border _moeBackdropLayer;
        private Border _ipCardRef;
        private Border _settingsGroupCardRef;
        private Border _logsEntryCardRef;

        // Logs View elements
        private StackPanel _logsListStack;

        public MainWindow(GuardCoordinator coordinator, bool startMinimized, bool autoArmOnStart)
        {
            _coordinator = coordinator;

            // Enforce optimal underlying anti-ban defaults silently (3s poll, 1 quick retry, popup + tray enabled)
            NormalizeCleanDefaults();

            this.Title = "Claude IP Guard";
            this.Width = 392;
            this.Height = 504;
            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;
            this.Background = Brushes.Transparent;
            this.ResizeMode = ResizeMode.NoResize;
            this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            this.FontFamily = ThemePalette.BaseFont;

            _tray = new TrayManager(
                _coordinator,
                ShowAndActivateWindow,
                ToggleGuardFromUiAsync,
                SafeLaunchFromUiAsync,
                ExitApplicationCompletely);

            if (_tray.WindowIcon != null)
            {
                this.Icon = _tray.WindowIcon;
            }

            BuildWindowTree();
            SyncControlsFromConfig(_coordinator.Config);
            RefreshHeroAndTelemetry();
            RebuildLogsView();
            SwitchToPage(PageKind.Hero);

            _coordinator.StateOrTelemetryChanged += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    RefreshHeroAndTelemetry();
                    _tray.UpdateTrayState();
                }));
            };

            _coordinator.LogsChanged += delegate
            {
                Dispatcher.BeginInvoke(new Action(RebuildLogsView));
            };

            _coordinator.EmergencyTripped += OnEmergencyTripped;

            _processBadgeTimer = new DispatcherTimer();
            _processBadgeTimer.Interval = TimeSpan.FromSeconds(1.2);
            _processBadgeTimer.Tick += delegate { RefreshClaudeRunningIndicator(); };
            _processBadgeTimer.Start();

            this.Loaded += async delegate
            {
                await _coordinator.RefreshProbeOnceAsync();
                if (autoArmOnStart && _coordinator.State == GuardState.Stopped)
                {
                    await _coordinator.ArmGuardAsync(false);
                }
                if (startMinimized)
                {
                    this.Hide();
                }
            };

            this.Closing += OnWindowClosing;
        }

        private void NormalizeCleanDefaults()
        {
            GuardConfig cfg = _coordinator.Config;
            cfg.PollIntervalSeconds = 3;
            cfg.MaxTimeoutRetries = 1;
            cfg.ShowTopMostPopup = true;
            cfg.MinimizeToTrayOnClose = true;
            _coordinator.UpdateConfig(cfg);
        }

        private void BuildWindowTree()
        {
            Border outerCard = new Border
            {
                Margin = new Thickness(16),
                CornerRadius = new CornerRadius(22),
                Background = ThemePalette.CanvasBg,
                BorderBrush = ThemePalette.WindowBorder,
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(28, 27, 24),
                    BlurRadius = 26,
                    ShadowDepth = 6,
                    Opacity = 0.14
                }
            };

            Grid cardClipContainer = new Grid();
            cardClipContainer.SizeChanged += delegate(object s, SizeChangedEventArgs e)
            {
                cardClipContainer.Clip = new RectangleGeometry(
                    new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 21, 21);
            };

            // Claude Moe Theme Backdrop Layer (loaded from embedded moe_bg.jpg)
            _moeBackdropLayer = new Border { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            ImageSource moeImg = LoadEmbeddedMoeBackground();
            if (moeImg != null)
            {
                Grid bgLayers = new Grid();
                ImageBrush moeBrush = new ImageBrush(moeImg)
                {
                    Stretch = Stretch.UniformToFill,
                    Viewbox = new Rect(0.10, 0.0, 0.56, 1.0),
                    ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                    Opacity = 0.52
                };
                bgLayers.Children.Add(new Border { Background = moeBrush });

                LinearGradientBrush wash = new LinearGradientBrush();
                wash.StartPoint = new Point(0.5, 0);
                wash.EndPoint = new Point(0.5, 1);
                wash.GradientStops.Add(new GradientStop(Color.FromArgb(95, 250, 248, 245), 0.0));
                wash.GradientStops.Add(new GradientStop(Color.FromArgb(145, 250, 248, 245), 0.52));
                wash.GradientStops.Add(new GradientStop(Color.FromArgb(200, 250, 248, 245), 1.0));
                bgLayers.Children.Add(new Border { Background = wash });

                _moeBackdropLayer.Child = bgLayers;
            }
            cardClipContainer.Children.Add(_moeBackdropLayer);

            Grid shell = new Grid();
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // ================= TOP BAR (Draggable) =================
            Border topBar = new Border
            {
                Background = Brushes.Transparent,
                Padding = new Thickness(20, 12, 14, 4)
            };
            topBar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    try { this.DragMove(); } catch { }
                }
            };

            DockPanel topDock = new DockPanel();

            // Right window controls
            StackPanel rightIcons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(rightIcons, Dock.Right);

            _clearLogsTopBtn = UiFactory.CreatePillButton(
                "清空",
                ThemePalette.MutedBg,
                ThemePalette.MutedHover,
                null,
                ThemePalette.InkSecondary,
                11.5,
                new Thickness(10, 4, 10, 4),
                7);
            _clearLogsTopBtn.Margin = new Thickness(0, 0, 6, 0);
            _clearLogsTopBtn.Visibility = Visibility.Collapsed;
            _clearLogsTopBtn.Click += delegate { _coordinator.ClearLogs(); };
            rightIcons.Children.Add(_clearLogsTopBtn);

            _gearBtn = UiFactory.CreateIconButton(VectorIcons.Gear, 15.5, ThemePalette.InkSecondary, "偏好设置");
            _gearBtn.Margin = new Thickness(0, 0, 2, 0);
            _gearBtn.Click += delegate { SwitchToPage(PageKind.Settings); };
            rightIcons.Children.Add(_gearBtn);

            Button minBtn = UiFactory.CreateIconButton(VectorIcons.MinimizeLine, 14, ThemePalette.InkSecondary, "最小化");
            minBtn.Margin = new Thickness(0, 0, 2, 0);
            minBtn.Click += delegate { this.WindowState = WindowState.Minimized; };
            rightIcons.Children.Add(minBtn);

            Button closeBtn = UiFactory.CreateIconButton(VectorIcons.CloseCross, 13.5, ThemePalette.InkSecondary, "隐藏至托盘");
            closeBtn.Click += delegate { this.Close(); };
            rightIcons.Children.Add(closeBtn);

            topDock.Children.Add(rightIcons);

            // Left Brand (Hero page)
            _brandLeftPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            Ellipse brandDot = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = ThemePalette.ClaudeOrange,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            _brandLeftPanel.Children.Add(brandDot);
            _brandLeftPanel.Children.Add(new TextBlock
            {
                Text = "Claude Guard",
                Foreground = ThemePalette.InkSecondary,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            topDock.Children.Add(_brandLeftPanel);

            // Left Back Button + Title (Settings & Logs subpages)
            _subPageLeftPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            Button backBtn = UiFactory.CreateIconButton(VectorIcons.ArrowLeft, 15.5, ThemePalette.InkPrimary, "返回");
            backBtn.Margin = new Thickness(-4, 0, 6, 0);
            backBtn.Click += delegate
            {
                if (_currentPage == PageKind.Logs) SwitchToPage(PageKind.Settings);
                else SwitchToPage(PageKind.Hero);
            };
            _subPageLeftPanel.Children.Add(backBtn);

            _subPageTitleText = new TextBlock
            {
                Text = "偏好设置",
                Foreground = ThemePalette.InkPrimary,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            _subPageLeftPanel.Children.Add(_subPageTitleText);
            topDock.Children.Add(_subPageLeftPanel);

            topBar.Child = topDock;
            Grid.SetRow(topBar, 0);
            shell.Children.Add(topBar);

            // ================= PAGE HOST =================
            Grid pageHost = new Grid { Margin = new Thickness(22, 4, 22, 20) };
            _heroPage = BuildHeroPage();
            _settingsPage = BuildSettingsPage();
            _logsPage = BuildLogsPage();

            pageHost.Children.Add(_heroPage);
            pageHost.Children.Add(_settingsPage);
            pageHost.Children.Add(_logsPage);

            Grid.SetRow(pageHost, 1);
            shell.Children.Add(pageHost);

            cardClipContainer.Children.Add(shell);
            outerCard.Child = cardClipContainer;
            this.Content = outerCard;
        }

        private static ImageSource LoadEmbeddedMoeBackground()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("ClaudeIPGuard.moe_bg.jpg"))
                {
                    if (s == null) return null;
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = s;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        private FrameworkElement BuildHeroPage()
        {
            Grid heroGrid = new Grid();
            heroGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Center Hero Switch
            heroGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // IP Capsule
            heroGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Safe Launch Button

            // -------- ELEMENT 1: CENTER HERO SWITCH --------
            StackPanel centerCol = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 6)
            };

            Grid ringStage = new Grid
            {
                Width = 134,
                Height = 134,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            _outerHaloRing = new Ellipse
            {
                Width = 132,
                Height = 132,
                Fill = ThemePalette.ClaudeOrangeHalo,
                Opacity = 0.0,
                IsHitTestVisible = false
            };
            ringStage.Children.Add(_outerHaloRing);

            _middleHaloRing = new Ellipse
            {
                Width = 114,
                Height = 114,
                Fill = ThemePalette.MutedBg,
                Opacity = 0.65,
                IsHitTestVisible = false
            };
            ringStage.Children.Add(_middleHaloRing);

            _heroCircleShadow = new DropShadowEffect
            {
                Color = ThemePalette.ColorFromHex(ThemePalette.ClaudeOrangeHex),
                BlurRadius = 22,
                ShadowDepth = 4,
                Opacity = 0.0
            };

            _heroIconHost = new ContentControl
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };

            _heroSwitchCircle = new Border
            {
                Width = 96,
                Height = 96,
                CornerRadius = new CornerRadius(48),
                Background = ThemePalette.MutedBg,
                BorderBrush = ThemePalette.WindowBorder,
                BorderThickness = new Thickness(1.5),
                Cursor = Cursors.Hand,
                Effect = _heroCircleShadow,
                Child = _heroIconHost
            };

            _heroSwitchCircle.MouseEnter += delegate
            {
                GuardState st = _coordinator.State;
                if (st == GuardState.ArmedSafe) _heroSwitchCircle.Background = ThemePalette.ClaudeOrangeHover;
                else if (st == GuardState.TrippedLocked) _heroSwitchCircle.Background = ThemePalette.AlertRedHover;
                else
                {
                    _heroSwitchCircle.Background = ThemePalette.ClaudeOrangeSoftBg;
                    _heroSwitchCircle.BorderBrush = ThemePalette.ClaudeOrangeSoftBorder;
                }
            };

            _heroSwitchCircle.MouseLeave += delegate
            {
                ApplyHeroSwitchColors(_coordinator.State);
            };

            _heroSwitchCircle.MouseLeftButtonUp += async delegate
            {
                await ToggleGuardFromUiAsync();
            };

            ringStage.Children.Add(_heroSwitchCircle);
            centerCol.Children.Add(ringStage);

            _heroStateTitle = new TextBlock
            {
                Text = "未开启守护",
                Foreground = ThemePalette.InkPrimary,
                FontSize = 16.5,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 8, 0, 2)
            };
            centerCol.Children.Add(_heroStateTitle);

            _heroStateSubtitle = new TextBlock
            {
                Text = "点击圆环锁定当前出口 IP",
                Foreground = ThemePalette.InkSecondary,
                FontSize = 12,
                TextAlignment = TextAlignment.Center
            };
            centerCol.Children.Add(_heroStateSubtitle);

            Grid.SetRow(centerCol, 0);
            heroGrid.Children.Add(centerCol);

            // -------- ELEMENT 2: ZERO-INPUT IP CAPSULE CARD --------
            _ipCardRef = new Border
            {
                Background = ThemePalette.CardBg,
                BorderBrush = ThemePalette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(15),
                Padding = new Thickness(15, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 11)
            };
            Border ipCard = _ipCardRef;

            StackPanel ipCardRoot = new StackPanel();

            // Display Mode (Default)
            _ipDisplayView = new Grid();
            _ipDisplayView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _ipDisplayView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel ipLeftCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            StackPanel ipLabelRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _liveIpTitleLabel = new TextBlock
            {
                Text = "当前出口",
                Foreground = ThemePalette.InkTertiary,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            ipLabelRow.Children.Add(_liveIpTitleLabel);

            _refreshSpinTransform = new RotateTransform(0);
            _refreshIconElement = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 12, ThemePalette.InkTertiary, 1.9);
            _refreshIconElement.RenderTransformOrigin = new Point(0.5, 0.5);
            _refreshIconElement.RenderTransform = _refreshSpinTransform;

            _refreshMiniBtn = new Button
            {
                Width = 22,
                Height = 22,
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = "刷新出口 IP",
                Content = _refreshIconElement
            };
            ControlTemplate plainBtnTpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory plainBd = new FrameworkElementFactory(typeof(Border));
            plainBd.Name = "RefBd";
            plainBd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            plainBd.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
            plainBd.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            plainBtnTpl.VisualTree = plainBd;

            Trigger refHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            refHover.Setters.Add(new Setter(Border.BackgroundProperty, ThemePalette.ClaudeOrangeSoftBg, "RefBd"));
            plainBtnTpl.Triggers.Add(refHover);

            _refreshMiniBtn.Template = plainBtnTpl;
            _refreshMiniBtn.Click += async delegate
            {
                await TriggerManualRefreshWithFeedbackAsync();
            };
            ipLabelRow.Children.Add(_refreshMiniBtn);
            ipLeftCol.Children.Add(ipLabelRow);

            StackPanel ipNumberRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0)
            };
            _liveIpValueText = new TextBlock
            {
                Text = "正在检测...",
                Foreground = ThemePalette.InkPrimary,
                FontFamily = ThemePalette.MonoFont,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            };
            ipNumberRow.Children.Add(_liveIpValueText);

            _liveLocBadge = new Border
            {
                Background = ThemePalette.ClaudeOrangeSoftBg,
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 1.5, 6, 1.5),
                VerticalAlignment = VerticalAlignment.Center
            };
            _liveLocText = new TextBlock
            {
                Text = "--",
                Foreground = ThemePalette.ClaudeOrangeHover,
                FontSize = 11,
                FontWeight = FontWeights.Bold
            };
            _liveLocBadge.Child = _liveLocText;
            ipNumberRow.Children.Add(_liveLocBadge);
            ipLeftCol.Children.Add(ipNumberRow);

            Grid.SetColumn(ipLeftCol, 0);
            _ipDisplayView.Children.Add(ipLeftCol);

            // Right Mode Chip Button (click to edit target IP inline)
            StackPanel chipContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _modeEditChipLabel = new TextBlock
            {
                Text = "自动锁定",
                Foreground = ThemePalette.InkSecondary,
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            chipContent.Children.Add(_modeEditChipLabel);
            chipContent.Children.Add(VectorIcons.CreateStrokeIcon(VectorIcons.Pencil, 11, ThemePalette.ClaudeOrange, 1.9));

            _modeEditChipBtn = UiFactory.CreatePillButton(
                chipContent,
                ThemePalette.CanvasBg,
                ThemePalette.MutedBg,
                ThemePalette.WindowBorder,
                ThemePalette.InkSecondary,
                11.5,
                new Thickness(10, 6, 10, 6),
                9);
            _modeEditChipBtn.VerticalAlignment = VerticalAlignment.Center;
            _modeEditChipBtn.ToolTip = "设置目标 IP 或切换自动获取";
            _modeEditChipBtn.Click += delegate { SetInlineIpEditorOpen(true); };

            Grid.SetColumn(_modeEditChipBtn, 1);
            _ipDisplayView.Children.Add(_modeEditChipBtn);
            ipCardRoot.Children.Add(_ipDisplayView);

            // Inline Edit Mode (Collapsed by default!)
            _ipEditView = new StackPanel { Visibility = Visibility.Collapsed };

            _inlineSourceSelector = new WarmPillSelector(
                new string[] { "自动获取本机代理 IP", "手动指定目标" },
                new int[] { (int)IpSourceMode.AutoProxy, (int)IpSourceMode.ManualTarget },
                (int)IpSourceMode.AutoProxy);
            _inlineSourceSelector.SelectionChanged += async delegate
            {
                UpdateInlineEditorFieldsVisibility();
                if (_inlineSourceSelector.SelectedValue == (int)IpSourceMode.AutoProxy &&
                    (_stagedAutoProbe == null || !_stagedAutoProbe.Success))
                {
                    await RunInlineProxyDetectAsync();
                }
            };
            _ipEditView.Children.Add(_inlineSourceSelector);

            // Auto-Proxy Detected IP Preview Box (shows exact detected IP + region + proxy route)
            _inlineAutoPreviewBox = new Border
            {
                Background = ThemePalette.InputBg,
                BorderBrush = ThemePalette.WindowBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 9, 0, 9)
            };

            StackPanel autoPrevCol = new StackPanel();
            StackPanel autoIpRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _inlineDetectedIpText = new TextBlock
            {
                Text = "正在检测代理出口...",
                Foreground = ThemePalette.InkPrimary,
                FontFamily = ThemePalette.MonoFont,
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            };
            autoIpRow.Children.Add(_inlineDetectedIpText);

            _inlineDetectedLocBadge = new Border
            {
                Background = ThemePalette.ClaudeOrangeSoftBg,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 1, 6, 1),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _inlineDetectedLocText = new TextBlock
            {
                Text = "--",
                Foreground = ThemePalette.ClaudeOrangeHover,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold
            };
            _inlineDetectedLocBadge.Child = _inlineDetectedLocText;
            autoIpRow.Children.Add(_inlineDetectedLocBadge);
            autoPrevCol.Children.Add(autoIpRow);

            _inlineDetectedRouteText = new TextBlock
            {
                Text = "点击下方“检测代理 IP”可重新刷新核对",
                Foreground = ThemePalette.InkTertiary,
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            autoPrevCol.Children.Add(_inlineDetectedRouteText);
            _inlineAutoPreviewBox.Child = autoPrevCol;
            _ipEditView.Children.Add(_inlineAutoPreviewBox);

            // Manual Target Input Group
            _inlineManualGroup = new StackPanel
            {
                Margin = new Thickness(0, 8, 0, 9),
                Visibility = Visibility.Collapsed
            };
            _inlineManualHintLabel = new TextBlock
            {
                Text = "输入要锁定的目标 IP 地址",
                Foreground = ThemePalette.InkTertiary,
                FontSize = 11,
                Margin = new Thickness(2, 0, 0, 4)
            };
            _inlineManualGroup.Children.Add(_inlineManualHintLabel);

            _inlineInputWrap = new Border
            {
                Background = ThemePalette.InputBg,
                BorderBrush = ThemePalette.ClaudeOrangeSoftBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 6, 10, 6)
            };
            _inlineTargetInputBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = ThemePalette.InkPrimary,
                CaretBrush = ThemePalette.ClaudeOrange,
                FontFamily = ThemePalette.MonoFont,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _inlineTargetInputBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    CommitInlineIpEdit();
                }
                else if (e.Key == Key.Escape)
                {
                    SetInlineIpEditorOpen(false);
                }
            };
            _inlineInputWrap.Child = _inlineTargetInputBox;
            _inlineManualGroup.Children.Add(_inlineInputWrap);
            _ipEditView.Children.Add(_inlineManualGroup);

            // Action Bar: Left = [检测代理 IP] (only in Auto mode), Right = [取消] [完成]
            DockPanel editBottomBar = new DockPanel();

            StackPanel rightEditActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(rightEditActions, Dock.Right);

            Button cancelEditBtn = UiFactory.CreatePillButton(
                "取消",
                ThemePalette.MutedBg,
                ThemePalette.MutedHover,
                null,
                ThemePalette.InkSecondary,
                11.5,
                new Thickness(12, 5, 12, 5),
                7);
            cancelEditBtn.Margin = new Thickness(0, 0, 6, 0);
            cancelEditBtn.Click += delegate { SetInlineIpEditorOpen(false); };
            rightEditActions.Children.Add(cancelEditBtn);

            _doneEditBtn = UiFactory.CreatePillButton(
                "完成",
                ThemePalette.ClaudeOrange,
                ThemePalette.ClaudeOrangeHover,
                null,
                Brushes.White,
                11.5,
                new Thickness(15, 5, 15, 5),
                7);
            _doneEditBtn.Click += delegate { CommitInlineIpEdit(); };
            rightEditActions.Children.Add(_doneEditBtn);
            editBottomBar.Children.Add(rightEditActions);

            StackPanel detectBtnContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            detectBtnContent.Children.Add(VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 11.5, ThemePalette.ClaudeOrangeHover, 1.9));
            TextBlock detectBtnText = new TextBlock
            {
                Text = "检测代理 IP",
                Foreground = ThemePalette.ClaudeOrangeHover,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            detectBtnContent.Children.Add(detectBtnText);

            _detectProxyBtn = UiFactory.CreatePillButton(
                detectBtnContent,
                ThemePalette.ClaudeOrangeSoftBg,
                ThemePalette.ClaudeOrangeSoftBorder,
                null,
                ThemePalette.ClaudeOrangeHover,
                11.5,
                new Thickness(10, 5, 11, 5),
                7);
            _detectProxyBtn.HorizontalAlignment = HorizontalAlignment.Left;
            _detectProxyBtn.Click += async delegate
            {
                await RunInlineProxyDetectAsync();
            };
            editBottomBar.Children.Add(_detectProxyBtn);

            _ipEditView.Children.Add(editBottomBar);
            ipCardRoot.Children.Add(_ipEditView);

            ipCard.Child = ipCardRoot;
            Grid.SetRow(ipCard, 1);
            heroGrid.Children.Add(ipCard);

            // -------- ELEMENT 3: BOTTOM SAFE LAUNCH BUTTON --------
            StackPanel launchContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _claudeLiveDot = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = ThemePalette.ClaudeOrange,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Visibility = Visibility.Collapsed
            };
            launchContent.Children.Add(_claudeLiveDot);

            _safeLaunchLabel = new TextBlock
            {
                Text = "安全启动 Claude",
                Foreground = ThemePalette.InkPrimary,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0)
            };
            launchContent.Children.Add(_safeLaunchLabel);
            launchContent.Children.Add(VectorIcons.CreateStrokeIcon(VectorIcons.LaunchArrow, 13.5, ThemePalette.ClaudeOrange, 2.0));

            _safeLaunchBtn = UiFactory.CreatePillButton(
                launchContent,
                ThemePalette.CardBg,
                ThemePalette.ClaudeOrangeSoftBg,
                ThemePalette.WindowBorder,
                ThemePalette.InkPrimary,
                13.5,
                new Thickness(16, 11, 16, 11),
                14);
            _safeLaunchBtn.Click += async delegate { await SafeLaunchFromUiAsync(); };

            Grid.SetRow(_safeLaunchBtn, 2);
            heroGrid.Children.Add(_safeLaunchBtn);

            return heroGrid;
        }

        private FrameworkElement BuildSettingsPage()
        {
            StackPanel settingsRoot = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };

            _settingsGroupCardRef = new Border
            {
                Background = ThemePalette.CardBg,
                BorderBrush = ThemePalette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(15),
                Padding = new Thickness(15, 2, 15, 2)
            };
            Border groupCard = _settingsGroupCardRef;

            StackPanel rows = new StackPanel();

            // 1. Strictness Row
            StackPanel row1 = new StackPanel { Margin = new Thickness(0, 6, 0, 7) };
            row1.Children.Add(new TextBlock
            {
                Text = "异常判定严格度",
                Foreground = ThemePalette.InkPrimary,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            });
            _strictnessSelector = new WarmPillSelector(
                new string[] { "单 IP 锁定", "同网段 /24", "锁定国家" },
                new int[] { (int)MatchStrictness.ExactIp, (int)MatchStrictness.Subnet24, (int)MatchStrictness.CountryLock },
                (int)MatchStrictness.ExactIp);
            _strictnessSelector.SelectionChanged += delegate { SaveSettingsFromControls(); };
            row1.Children.Add(_strictnessSelector);
            rows.Children.Add(row1);

            rows.Children.Add(CreateHairline());

            // 2. Custom Local Proxy Port Row
            StackPanel row2 = new StackPanel { Margin = new Thickness(0, 7, 0, 7) };
            DockPanel row2Top = new DockPanel();
            _customProxySwitch = new ClaudeToggleSwitch(false);
            DockPanel.SetDock(_customProxySwitch, Dock.Right);
            _customProxySwitch.Toggled += delegate
            {
                _customProxyInputWrap.Visibility = _customProxySwitch.IsChecked ? Visibility.Visible : Visibility.Collapsed;
                SaveSettingsFromControls();
            };
            row2Top.Children.Add(_customProxySwitch);

            StackPanel row2Labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            row2Labels.Children.Add(new TextBlock
            {
                Text = "自定义本地代理端口",
                Foreground = ThemePalette.InkPrimary,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium
            });
            row2Labels.Children.Add(new TextBlock
            {
                Text = "默认自动跟随系统代理与 TUN",
                Foreground = ThemePalette.InkTertiary,
                FontSize = 10.5,
                Margin = new Thickness(0, 1, 0, 0)
            });
            row2Top.Children.Add(row2Labels);
            row2.Children.Add(row2Top);

            _customProxyInputWrap = new Border
            {
                Background = ThemePalette.InputBg,
                BorderBrush = ThemePalette.WindowBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 5, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _customProxyBox = new TextBox
            {
                Text = "127.0.0.1:10808",
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = ThemePalette.InkPrimary,
                CaretBrush = ThemePalette.ClaudeOrange,
                FontFamily = ThemePalette.MonoFont,
                FontSize = 12
            };
            _customProxyBox.LostFocus += delegate { SaveSettingsFromControls(); };
            _customProxyInputWrap.Child = _customProxyBox;
            row2.Children.Add(_customProxyInputWrap);
            rows.Children.Add(row2);

            rows.Children.Add(CreateHairline());

            // 3. Claude Moe Theme Switch
            rows.Children.Add(CreateToggleRow("Claude 娘化主题背景", out _moeThemeSwitch));

            rows.Children.Add(CreateHairline());

            // 4. Claude Splash Animation Switch
            rows.Children.Add(CreateToggleRow("启动 Claude 播放开屏动画", out _splashSwitch));

            rows.Children.Add(CreateHairline());

            // 5. Alert Sound Switch
            rows.Children.Add(CreateToggleRow("熔断时播放提示音", out _soundSwitch));

            rows.Children.Add(CreateHairline());

            // 6. Auto Start on Boot Switch
            rows.Children.Add(CreateToggleRow("开机自动后台守护", out _autoBootSwitch));

            groupCard.Child = rows;
            settingsRoot.Children.Add(groupCard);

            // Clean Logs Navigation Card
            _logsEntryCardRef = new Border
            {
                Background = ThemePalette.CardBg,
                BorderBrush = ThemePalette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(15, 10, 13, 10),
                Margin = new Thickness(0, 8, 0, 0),
                Cursor = Cursors.Hand
            };
            Border logsEntryCard = _logsEntryCardRef;
            logsEntryCard.MouseEnter += delegate { logsEntryCard.Background = ThemePalette.ClaudeOrangeSoftBg; };
            logsEntryCard.MouseLeave += delegate { ApplyMoeThemeAppearance(_coordinator.Config.EnableMoeTheme); };
            logsEntryCard.MouseLeftButtonUp += delegate { SwitchToPage(PageKind.Logs); };

            DockPanel logsDock = new DockPanel();
            StackPanel logsRight = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(logsRight, Dock.Right);
            _logsEntryCountText = new TextBlock
            {
                Text = "0 条",
                Foreground = ThemePalette.InkTertiary,
                FontSize = 12,
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            logsRight.Children.Add(_logsEntryCountText);
            logsRight.Children.Add(VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 13.5, ThemePalette.InkTertiary, 1.8));
            logsDock.Children.Add(logsRight);

            logsDock.Children.Add(new TextBlock
            {
                Text = "查看拦截与守护记录",
                Foreground = ThemePalette.InkPrimary,
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            });
            logsEntryCard.Child = logsDock;
            settingsRoot.Children.Add(logsEntryCard);

            return settingsRoot;
        }

        private FrameworkElement BuildLogsPage()
        {
            Border card = new Border
            {
                Background = ThemePalette.CardBg,
                BorderBrush = ThemePalette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(15),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 6, 0, 0)
            };

            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _logsListStack = new StackPanel();
            sv.Content = _logsListStack;
            card.Child = sv;
            return card;
        }

        private DockPanel CreateToggleRow(string labelText, out ClaudeToggleSwitch toggle)
        {
            DockPanel row = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
            toggle = new ClaudeToggleSwitch(true);
            DockPanel.SetDock(toggle, Dock.Right);
            toggle.Toggled += delegate { SaveSettingsFromControls(); };
            row.Children.Add(toggle);

            row.Children.Add(new TextBlock
            {
                Text = labelText,
                Foreground = ThemePalette.InkPrimary,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            });
            return row;
        }

        private static Border CreateHairline()
        {
            return new Border
            {
                Height = 1,
                Background = ThemePalette.Divider
            };
        }

        private void SwitchToPage(PageKind page)
        {
            _currentPage = page;
            _heroPage.Visibility = (page == PageKind.Hero) ? Visibility.Visible : Visibility.Collapsed;
            _settingsPage.Visibility = (page == PageKind.Settings) ? Visibility.Visible : Visibility.Collapsed;
            _logsPage.Visibility = (page == PageKind.Logs) ? Visibility.Visible : Visibility.Collapsed;

            _brandLeftPanel.Visibility = (page == PageKind.Hero) ? Visibility.Visible : Visibility.Collapsed;
            _subPageLeftPanel.Visibility = (page == PageKind.Hero) ? Visibility.Collapsed : Visibility.Visible;
            _gearBtn.Visibility = (page == PageKind.Hero) ? Visibility.Visible : Visibility.Collapsed;
            _clearLogsTopBtn.Visibility = (page == PageKind.Logs) ? Visibility.Visible : Visibility.Collapsed;

            if (page == PageKind.Settings)
            {
                _subPageTitleText.Text = "偏好设置";
            }
            else if (page == PageKind.Logs)
            {
                _subPageTitleText.Text = "守护记录";
            }
            this.Height = 504;
        }

        private async void SetInlineIpEditorOpen(bool open)
        {
            _ipEditExpanded = open;
            this.Height = 504;
            if (open)
            {
                GuardConfig cfg = _coordinator.Config;
                _inlineSourceSelector.SelectedValue = (int)cfg.SourceMode;
                if (cfg.Strictness == MatchStrictness.CountryLock)
                {
                    _inlineManualHintLabel.Text = "输入要锁定的目标国家代码（如 US）";
                    _inlineTargetInputBox.Text = string.IsNullOrEmpty(cfg.TargetCountry) ? "US" : cfg.TargetCountry;
                }
                else if (cfg.Strictness == MatchStrictness.Subnet24)
                {
                    _inlineManualHintLabel.Text = "输入要锁定的目标网段或基准 IP（如 198.51.100.0/24）";
                    _inlineTargetInputBox.Text = cfg.TargetIp ?? "";
                }
                else
                {
                    _inlineManualHintLabel.Text = "输入要锁定的固定目标 IP 地址";
                    _inlineTargetInputBox.Text = cfg.TargetIp ?? "";
                }

                _stagedAutoProbe = _coordinator.LastProbe;
                RenderStagedAutoProbePreview(_stagedAutoProbe);
                UpdateInlineEditorFieldsVisibility();

                _ipDisplayView.Visibility = Visibility.Collapsed;
                _ipEditView.Visibility = Visibility.Visible;

                // Automatically trigger a fresh probe when opening in Auto mode if none is cached yet
                if (cfg.SourceMode == IpSourceMode.AutoProxy && (_stagedAutoProbe == null || !_stagedAutoProbe.Success))
                {
                    await RunInlineProxyDetectAsync();
                }
            }
            else
            {
                _ipEditView.Visibility = Visibility.Collapsed;
                _ipDisplayView.Visibility = Visibility.Visible;
            }
        }

        private async Task RunInlineProxyDetectAsync()
        {
            if (_isDetectingInline) return;
            _isDetectingInline = true;
            _detectProxyBtn.IsEnabled = false;
            _doneEditBtn.IsEnabled = false;

            _inlineDetectedIpText.Text = "正在检测本机代理出口...";
            _inlineDetectedIpText.Foreground = ThemePalette.InkSecondary;
            _inlineDetectedLocBadge.Visibility = Visibility.Collapsed;
            _inlineDetectedRouteText.Text = "正在通过本机代理请求 claude.ai 分流节点...";

            try
            {
                ProbeResult fresh = await _coordinator.RefreshProbeOnceAsync();
                _stagedAutoProbe = fresh;
                RenderStagedAutoProbePreview(fresh);
            }
            finally
            {
                _isDetectingInline = false;
                _detectProxyBtn.IsEnabled = true;
                UpdateDoneButtonAvailability();
            }
        }

        private void RenderStagedAutoProbePreview(ProbeResult probe)
        {
            if (probe == null)
            {
                _inlineDetectedIpText.Text = "尚未检测，请点击下方检测";
                _inlineDetectedIpText.Foreground = ThemePalette.InkSecondary;
                _inlineDetectedLocBadge.Visibility = Visibility.Collapsed;
                _inlineDetectedRouteText.Text = "检测确认无误后点击“完成”锁定";
            }
            else if (!probe.Success)
            {
                _inlineDetectedIpText.Text = "代理出口检测失败";
                _inlineDetectedIpText.Foreground = ThemePalette.AlertRed;
                _inlineDetectedLocBadge.Visibility = Visibility.Collapsed;
                _inlineDetectedRouteText.Text = probe.ErrorMessage ?? "请检查本机代理是否开启";
            }
            else
            {
                bool risky = IpMatcher.IsHighRiskRegionForClaude(probe.Country);
                _inlineDetectedIpText.Text = probe.Ip;
                _inlineDetectedIpText.Foreground = risky ? ThemePalette.AlertRed : ThemePalette.InkPrimary;

                _inlineDetectedLocBadge.Visibility = Visibility.Visible;
                _inlineDetectedLocBadge.Background = risky ? ThemePalette.AlertRedSoftBg : ThemePalette.ClaudeOrangeSoftBg;
                _inlineDetectedLocText.Foreground = risky ? ThemePalette.AlertRed : ThemePalette.ClaudeOrangeHover;
                _inlineDetectedLocText.Text = string.IsNullOrEmpty(probe.Country) ? "--" : probe.Country;

                string routeInfo = string.IsNullOrEmpty(probe.RouteDescription) ? "本机代理" : probe.RouteDescription;
                _inlineDetectedRouteText.Text = risky
                    ? ("高危受限地区 (" + routeInfo + ") · 不建议直接锁定")
                    : string.Format("{0} · 核对无误后点击“完成”", routeInfo);
            }
            UpdateDoneButtonAvailability();
        }

        private void UpdateDoneButtonAvailability()
        {
            if (_doneEditBtn == null) return;
            bool isManual = (_inlineSourceSelector.SelectedValue == (int)IpSourceMode.ManualTarget);
            if (isManual)
            {
                _doneEditBtn.IsEnabled = true;
            }
            else
            {
                _doneEditBtn.IsEnabled = !_isDetectingInline && (_stagedAutoProbe != null && _stagedAutoProbe.Success);
            }
        }

        private void UpdateInlineEditorFieldsVisibility()
        {
            bool isManual = (_inlineSourceSelector.SelectedValue == (int)IpSourceMode.ManualTarget);
            _inlineAutoPreviewBox.Visibility = isManual ? Visibility.Collapsed : Visibility.Visible;
            _detectProxyBtn.Visibility = isManual ? Visibility.Collapsed : Visibility.Visible;
            _inlineManualGroup.Visibility = isManual ? Visibility.Visible : Visibility.Collapsed;
            UpdateDoneButtonAvailability();

            if (isManual)
            {
                _inlineTargetInputBox.Focus();
                _inlineTargetInputBox.SelectAll();
            }
        }

        private void CommitInlineIpEdit()
        {
            bool isManual = (_inlineSourceSelector.SelectedValue == (int)IpSourceMode.ManualTarget);
            if (!isManual)
            {
                if (_stagedAutoProbe != null && _stagedAutoProbe.Success)
                {
                    if (IpMatcher.IsHighRiskRegionForClaude(_stagedAutoProbe.Country))
                    {
                        MessageBoxResult confirm = MessageBox.Show(
                            this,
                            "当前检测到的出口位于受限高危地区：" + _stagedAutoProbe.FormattedIpAndLoc + "\n\n确定仍要将其设为本机代理基准 IP 吗？",
                            "高危出口提醒",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning,
                            MessageBoxResult.No);
                        if (confirm != MessageBoxResult.Yes)
                        {
                            return;
                        }
                    }
                    _coordinator.ApplyConfirmedAutoProbe(_stagedAutoProbe);
                }
                SetInlineIpEditorOpen(false);
                RefreshHeroAndTelemetry();
                return;
            }

            string val = (_inlineTargetInputBox.Text ?? "").Trim();
            if (string.IsNullOrEmpty(val))
            {
                MessageBox.Show(this, "请输入有效的目标值，或切换为“自动获取本机代理 IP”。", "目标为空", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            GuardConfig cfg = _coordinator.Config;
            cfg.SourceMode = IpSourceMode.ManualTarget;
            if (cfg.Strictness == MatchStrictness.CountryLock)
            {
                cfg.TargetCountry = val.ToUpperInvariant();
            }
            else
            {
                cfg.TargetIp = val;
            }
            _coordinator.UpdateConfig(cfg);
            SetInlineIpEditorOpen(false);
            RefreshHeroAndTelemetry();
        }

        private void SyncControlsFromConfig(GuardConfig cfg)
        {
            _suppressEvents = true;
            try
            {
                _strictnessSelector.SelectedValue = (int)cfg.Strictness;
                bool customProxy = (cfg.ProxyMode == ProxyAccessMode.CustomLocalProxy);
                _customProxySwitch.SetSilent(customProxy);
                _customProxyInputWrap.Visibility = customProxy ? Visibility.Visible : Visibility.Collapsed;
                _customProxyBox.Text = string.IsNullOrEmpty(cfg.CustomProxyAddress) ? "127.0.0.1:10808" : cfg.CustomProxyAddress;

                _moeThemeSwitch.SetSilent(cfg.EnableMoeTheme);
                _splashSwitch.SetSilent(cfg.EnableSplashAnimation);
                _soundSwitch.SetSilent(cfg.PlayAlertSound);
                _autoBootSwitch.SetSilent(cfg.AutoStartOnBoot);

                ApplyMoeThemeAppearance(cfg.EnableMoeTheme);
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        private void SaveSettingsFromControls()
        {
            if (_suppressEvents) return;
            GuardConfig cfg = _coordinator.Config;
            cfg.Strictness = (MatchStrictness)_strictnessSelector.SelectedValue;
            cfg.ProxyMode = _customProxySwitch.IsChecked ? ProxyAccessMode.CustomLocalProxy : ProxyAccessMode.AutoSystemOrTun;
            cfg.CustomProxyAddress = (_customProxyBox.Text ?? "").Trim();
            cfg.EnableMoeTheme = _moeThemeSwitch.IsChecked;
            cfg.EnableSplashAnimation = _splashSwitch.IsChecked;
            cfg.PlayAlertSound = _soundSwitch.IsChecked;
            cfg.AutoStartOnBoot = _autoBootSwitch.IsChecked;
            cfg.AutoArmOnStartup = _autoBootSwitch.IsChecked;
            cfg.PollIntervalSeconds = 3;
            cfg.MaxTimeoutRetries = 1;
            cfg.ShowTopMostPopup = true;
            cfg.MinimizeToTrayOnClose = true;
            _coordinator.UpdateConfig(cfg);
            ApplyMoeThemeAppearance(cfg.EnableMoeTheme);
            RefreshHeroAndTelemetry();
        }

        private void ApplyMoeThemeAppearance(bool enabled)
        {
            if (_moeBackdropLayer != null)
            {
                _moeBackdropLayer.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            }
            Brush translucentCard = new SolidColorBrush(Color.FromArgb(224, 255, 255, 255));
            translucentCard.Freeze();
            Brush targetCardBg = enabled ? translucentCard : ThemePalette.CardBg;

            if (_ipCardRef != null) _ipCardRef.Background = targetCardBg;
            if (_settingsGroupCardRef != null) _settingsGroupCardRef.Background = targetCardBg;
            if (_logsEntryCardRef != null) _logsEntryCardRef.Background = targetCardBg;
            if (_safeLaunchBtn != null) _safeLaunchBtn.Background = targetCardBg;
        }

        private void ApplyHeroSwitchColors(GuardState st)
        {
            if (st == GuardState.ArmedSafe)
            {
                _heroSwitchCircle.Background = ThemePalette.ClaudeOrange;
                _heroSwitchCircle.BorderBrush = ThemePalette.ClaudeOrange;
                _heroCircleShadow.Color = ThemePalette.ColorFromHex(ThemePalette.ClaudeOrangeHex);
                _heroCircleShadow.Opacity = 0.36;
                _middleHaloRing.Fill = ThemePalette.ClaudeOrangeHalo;
                _outerHaloRing.Fill = ThemePalette.ClaudeOrangeHalo;
                _heroIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ShieldCheck, 36, Brushes.White, 2.0);
                StartHaloBreathing(true);
            }
            else if (st == GuardState.TrippedLocked)
            {
                _heroSwitchCircle.Background = ThemePalette.AlertRed;
                _heroSwitchCircle.BorderBrush = ThemePalette.AlertRed;
                _heroCircleShadow.Color = ThemePalette.ColorFromHex("#C93B3B");
                _heroCircleShadow.Opacity = 0.34;
                _middleHaloRing.Fill = ThemePalette.AlertRedHalo;
                _outerHaloRing.Fill = ThemePalette.AlertRedHalo;
                _heroIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ShieldAlert, 36, Brushes.White, 2.0);
                StartHaloBreathing(true);
            }
            else
            {
                _heroSwitchCircle.Background = ThemePalette.MutedBg;
                _heroSwitchCircle.BorderBrush = ThemePalette.WindowBorder;
                _heroCircleShadow.Opacity = 0.0;
                _middleHaloRing.Fill = ThemePalette.MutedBg;
                _heroIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.PowerGlyph, 32, ThemePalette.InkSecondary, 2.0);
                StartHaloBreathing(false);
            }
        }

        private void StartHaloBreathing(bool active)
        {
            if (!active)
            {
                _outerHaloRing.BeginAnimation(UIElement.OpacityProperty, null);
                _outerHaloRing.Opacity = 0.0;
                return;
            }

            DoubleAnimation breathe = new DoubleAnimation
            {
                From = 0.22,
                To = 0.78,
                Duration = TimeSpan.FromSeconds(1.8),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            _outerHaloRing.BeginAnimation(UIElement.OpacityProperty, breathe);
        }

        private void RefreshHeroAndTelemetry()
        {
            GuardState st = _coordinator.State;
            GuardConfig cfg = _coordinator.Config;
            ProbeResult probe = _coordinator.LastProbe;

            ApplyHeroSwitchColors(st);

            if (st == GuardState.ArmedSafe)
            {
                _heroStateTitle.Text = "正在实时守护";
                _heroStateTitle.Foreground = ThemePalette.InkPrimary;
                _heroStateSubtitle.Text = "已锁定基准 · 异常波动即刻关闭 Claude";
            }
            else if (st == GuardState.TrippedLocked)
            {
                _heroStateTitle.Text = "异常已熔断封锁";
                _heroStateTitle.Foreground = ThemePalette.AlertRed;
                _heroStateSubtitle.Text = "持续阻止 Claude 运行 · IP 恢复后自动解除";
            }
            else
            {
                _heroStateTitle.Text = "未开启守护";
                _heroStateTitle.Foreground = ThemePalette.InkPrimary;
                _heroStateSubtitle.Text = "点击圆环锁定当前出口 IP";
            }

            // IP Capsule Display
            if (probe == null)
            {
                _liveIpValueText.Text = "正在检测...";
                _liveIpValueText.Foreground = ThemePalette.InkSecondary;
                _liveLocText.Text = "--";
            }
            else if (!probe.Success)
            {
                _liveIpValueText.Text = "连接未就绪";
                _liveIpValueText.Foreground = ThemePalette.AlertRed;
                _liveLocBadge.Background = ThemePalette.AlertRedSoftBg;
                _liveLocText.Foreground = ThemePalette.AlertRed;
                _liveLocText.Text = "断流";
            }
            else
            {
                bool risky = IpMatcher.IsHighRiskRegionForClaude(probe.Country);
                _liveIpValueText.Text = probe.Ip;
                _liveIpValueText.Foreground = risky ? ThemePalette.AlertRed : ThemePalette.InkPrimary;

                _liveLocBadge.Background = risky ? ThemePalette.AlertRedSoftBg : ThemePalette.ClaudeOrangeSoftBg;
                _liveLocText.Foreground = risky ? ThemePalette.AlertRed : ThemePalette.ClaudeOrangeHover;
                _liveLocText.Text = string.IsNullOrEmpty(probe.Country) ? "--" : probe.Country;
            }

            // Right Mode Chip Text
            if (cfg.SourceMode == IpSourceMode.AutoProxy)
            {
                if (st != GuardState.Stopped && !string.IsNullOrEmpty(cfg.TargetIp))
                {
                    _modeEditChipLabel.Text = "已锁自动";
                }
                else
                {
                    _modeEditChipLabel.Text = "自动锁定";
                }
            }
            else
            {
                string manualShort = (cfg.Strictness == MatchStrictness.CountryLock)
                    ? cfg.TargetCountry
                    : cfg.TargetIp;
                if (string.IsNullOrEmpty(manualShort)) manualShort = "未设目标";
                else if (manualShort.Length > 15) manualShort = manualShort.Substring(0, 14) + "…";
                _modeEditChipLabel.Text = manualShort;
            }

            RefreshClaudeRunningIndicator();
        }

        private void RefreshClaudeRunningIndicator()
        {
            int count = ClaudeProcessGuard.CountRunningClaudeProcesses();
            if (count > 0)
            {
                _claudeLiveDot.Visibility = Visibility.Visible;
                _safeLaunchLabel.Text = "Claude 运行中";
            }
            else
            {
                _claudeLiveDot.Visibility = Visibility.Collapsed;
                _safeLaunchLabel.Text = "安全启动 Claude";
            }
        }

        private void RebuildLogsView()
        {
            List<GuardLogEntry> entries = _coordinator.GetLogsSnapshot();
            if (_logsEntryCountText != null)
            {
                _logsEntryCountText.Text = string.Format("{0} 条", entries.Count);
            }
            if (_logsListStack == null) return;

            _logsListStack.Children.Clear();
            if (entries.Count == 0)
            {
                _logsListStack.Children.Add(new TextBlock
                {
                    Text = "暂无拦截或状态记录",
                    Foreground = ThemePalette.InkTertiary,
                    FontSize = 12.5,
                    TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, 40, 0, 0)
                });
                return;
            }

            int max = Math.Min(entries.Count, 60);
            for (int i = 0; i < max; i++)
            {
                GuardLogEntry item = entries[i];
                Border row = new Border
                {
                    Padding = new Thickness(6, 8, 6, 8),
                    BorderBrush = ThemePalette.Divider,
                    BorderThickness = new Thickness(0, 0, 0, i < max - 1 ? 1 : 0)
                };

                StackPanel col = new StackPanel();
                DockPanel head = new DockPanel();

                TextBlock timeBlk = new TextBlock
                {
                    Text = item.TimeText,
                    Foreground = ThemePalette.InkTertiary,
                    FontFamily = ThemePalette.MonoFont,
                    FontSize = 11
                };
                DockPanel.SetDock(timeBlk, Dock.Right);
                head.Children.Add(timeBlk);

                Brush dotBrush = ThemePalette.InkTertiary;
                if (item.Level == "KILL" || item.Level == "LOCK") dotBrush = ThemePalette.AlertRed;
                else if (item.Level == "RECOVER" || item.Level == "INFO") dotBrush = ThemePalette.ClaudeOrange;

                StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal };
                titleRow.Children.Add(new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = dotBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                });
                titleRow.Children.Add(new TextBlock
                {
                    Text = item.Summary,
                    Foreground = (item.Level == "KILL") ? ThemePalette.AlertRed : ThemePalette.InkPrimary,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                head.Children.Add(titleRow);
                col.Children.Add(head);

                if (!string.IsNullOrEmpty(item.Detail))
                {
                    col.Children.Add(new TextBlock
                    {
                        Text = item.Detail,
                        Foreground = ThemePalette.InkSecondary,
                        FontSize = 11.5,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(12, 2, 0, 0)
                    });
                }

                row.Child = col;
                _logsListStack.Children.Add(row);
            }
        }

        private async Task TriggerManualRefreshWithFeedbackAsync()
        {
            if (!_refreshMiniBtn.IsEnabled) return;
            _refreshMiniBtn.IsEnabled = false;
            _liveIpTitleLabel.Text = "正在检测...";
            _liveIpTitleLabel.Foreground = ThemePalette.ClaudeOrangeHover;

            _refreshIconElement = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 12, ThemePalette.ClaudeOrange, 2.0);
            _refreshIconElement.RenderTransformOrigin = new Point(0.5, 0.5);
            _refreshIconElement.RenderTransform = _refreshSpinTransform;
            _refreshMiniBtn.Content = _refreshIconElement;

            DoubleAnimation spinAnim = new DoubleAnimation
            {
                From = 0,
                To = 360,
                Duration = TimeSpan.FromMilliseconds(650),
                RepeatBehavior = RepeatBehavior.Forever
            };
            _refreshSpinTransform.BeginAnimation(RotateTransform.AngleProperty, spinAnim);

            try
            {
                await _coordinator.RefreshProbeOnceAsync();
            }
            finally
            {
                _refreshSpinTransform.BeginAnimation(RotateTransform.AngleProperty, null);
                _refreshSpinTransform.Angle = 0;

                _refreshIconElement = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 12, ThemePalette.InkTertiary, 1.9);
                _refreshIconElement.RenderTransformOrigin = new Point(0.5, 0.5);
                _refreshIconElement.RenderTransform = _refreshSpinTransform;
                _refreshMiniBtn.Content = _refreshIconElement;

                _liveIpTitleLabel.Text = "当前出口";
                _liveIpTitleLabel.Foreground = ThemePalette.InkTertiary;
                _refreshMiniBtn.IsEnabled = true;
            }
        }

        private async Task ToggleGuardFromUiAsync()
        {
            if (_ipEditExpanded)
            {
                CommitInlineIpEdit();
            }

            if (_coordinator.State != GuardState.Stopped)
            {
                _coordinator.StopGuard("手动关闭守护");
                return;
            }

            _heroSwitchCircle.IsEnabled = false;
            _heroStateSubtitle.Text = "正在核验代理出口并锁定...";
            try
            {
                Tuple<bool, string> res = await _coordinator.ArmGuardAsync(false);
                if (!res.Item1)
                {
                    if (res.Item2 != null && res.Item2.StartsWith("RISK_REGION:"))
                    {
                        string detected = res.Item2.Substring("RISK_REGION:".Length);
                        MessageBoxResult confirm = MessageBox.Show(
                            this,
                            "当前出口位于受限高危地区：" + detected + "\n\n" +
                            "中国大陆/香港/澳门等地区 IP 极易触发封号（可能未开启代理或分流未生效）。\n是否仍要强制锁定此 IP？",
                            "高危出口提醒",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning,
                            MessageBoxResult.No);

                        if (confirm == MessageBoxResult.Yes)
                        {
                            Tuple<bool, string> forced = await _coordinator.ArmGuardAsync(true);
                            if (!forced.Item1)
                            {
                                MessageBox.Show(this, forced.Item2, "开启失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                            }
                        }
                    }
                    else
                    {
                        ShowAndActivateWindow();
                        MessageBox.Show(this, res.Item2, "无法开启守护", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
            }
            finally
            {
                _heroSwitchCircle.IsEnabled = true;
                RefreshHeroAndTelemetry();
                _tray.UpdateTrayState();
            }
        }

        private async Task SafeLaunchFromUiAsync()
        {
            if (_ipEditExpanded)
            {
                CommitInlineIpEdit();
            }

            _safeLaunchBtn.IsEnabled = false;
            _safeLaunchLabel.Text = "正在核验出口...";
            try
            {
                Tuple<bool, string> res = await _coordinator.SafeLaunchClaudeAsync();
                if (!res.Item1)
                {
                    ShowAndActivateWindow();
                    MessageBox.Show(this, res.Item2, "已阻止启动 Claude", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            finally
            {
                _safeLaunchBtn.IsEnabled = true;
                RefreshClaudeRunningIndicator();
            }
        }

        private void OnEmergencyTripped(object sender, EmergencyAlertEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _tray.UpdateTrayState();
                ShowEmergencyPopup(e);
            }));
        }

        private void ShowEmergencyPopup(EmergencyAlertEventArgs e)
        {
            if (_activePopup == null || !_activePopup.IsLoaded)
            {
                _activePopup = new AlertPopupWindow(_coordinator, ShowAndActivateWindow);
                _activePopup.Closed += delegate { _activePopup = null; };
                _activePopup.UpdateAlertContent(e);
                _activePopup.Show();
            }
            else
            {
                _activePopup.UpdateAlertContent(e);
                _activePopup.Activate();
            }
        }

        public void ShowAndActivateWindow()
        {
            if (!this.IsVisible)
            {
                this.Show();
            }
            if (this.WindowState == WindowState.Minimized)
            {
                this.WindowState = WindowState.Normal;
            }
            this.Activate();
            this.Topmost = true;
            this.Topmost = false;
            this.Focus();
        }

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (!_forceExit)
            {
                e.Cancel = true;
                this.Hide();
                return;
            }

            if (_processBadgeTimer != null) _processBadgeTimer.Stop();
            if (_activePopup != null)
            {
                try { _activePopup.Close(); } catch { }
            }
            if (_tray != null)
            {
                _tray.Dispose();
                _tray = null;
            }
            _coordinator.Dispose();
        }

        public void ExitApplicationCompletely()
        {
            _forceExit = true;
            this.Close();
            if (Application.Current != null)
            {
                Application.Current.Shutdown();
            }
        }
    }
}
