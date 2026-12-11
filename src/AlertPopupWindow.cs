using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace ClaudeIPGuard
{
    public class AlertPopupWindow : Window
    {
        private readonly GuardCoordinator _coordinator;
        private readonly Action _openMainAction;
        private TextBlock _reasonText;
        private TextBlock _baselineText;
        private TextBlock _observedText;
        private TextBlock _liveLockBannerText;
        private Border _liveLockBannerBorder;

        public AlertPopupWindow(GuardCoordinator coordinator, Action openMainAction)
        {
            _coordinator = coordinator;
            _openMainAction = openMainAction;

            this.Title = "Claude IP 异常熔断警报";
            this.Width = 400;
            this.SizeToContent = SizeToContent.Height;
            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;
            this.Background = Brushes.Transparent;
            this.Topmost = true;
            this.ResizeMode = ResizeMode.NoResize;
            this.ShowInTaskbar = true;
            this.FontFamily = ThemePalette.BaseFont;

            System.Drawing.Icon unusedTrayIcon;
            ImageSource appIcon;
            TrayManager.LoadUnifiedAppIcons(out unusedTrayIcon, out appIcon);
            if (unusedTrayIcon != null) unusedTrayIcon.Dispose();
            if (appIcon != null) this.Icon = appIcon;

            BuildVisualTree();
            PositionTopRight();

            _coordinator.StateOrTelemetryChanged += OnCoordinatorStateChanged;
            this.Closed += delegate
            {
                _coordinator.StateOrTelemetryChanged -= OnCoordinatorStateChanged;
            };
        }

        private void PositionTopRight()
        {
            Rect workArea = SystemParameters.WorkArea;
            this.Left = Math.Max(20, workArea.Right - this.Width - 20);
            this.Top = Math.Max(20, workArea.Top + 20);
        }

        private void BuildVisualTree()
        {
            Border outer = new Border
            {
                Margin = new Thickness(14),
                CornerRadius = new CornerRadius(18),
                Background = ThemePalette.CanvasBg,
                BorderBrush = ThemePalette.AlertRedSoftBorder,
                BorderThickness = new Thickness(1.5),
                Padding = new Thickness(20, 18, 20, 18),
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(28, 27, 24),
                    BlurRadius = 24,
                    ShadowDepth = 6,
                    Opacity = 0.16
                }
            };

            outer.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    try { this.DragMove(); } catch { }
                }
            };

            StackPanel root = new StackPanel();

            // Header Row: Vector Shield Icon + Title + Close X
            DockPanel header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };

            Button closeBtn = UiFactory.CreateIconButton(VectorIcons.CloseCross, 13, ThemePalette.InkSecondary, "关闭");
            DockPanel.SetDock(closeBtn, Dock.Right);
            closeBtn.Click += delegate { this.Close(); };
            header.Children.Add(closeBtn);

            Border iconCircle = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = ThemePalette.AlertRedSoftBg,
                Margin = new Thickness(0, 0, 11, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = VectorIcons.CreateStrokeIcon(VectorIcons.ShieldAlert, 18, ThemePalette.AlertRed, 2.0)
            };
            DockPanel.SetDock(iconCircle, Dock.Left);
            header.Children.Add(iconCircle);

            StackPanel titleCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleCol.Children.Add(new TextBlock
            {
                Text = "IP 异常波动 · 已紧急关闭 Claude",
                Foreground = ThemePalette.InkPrimary,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold
            });
            _reasonText = new TextBlock
            {
                Foreground = ThemePalette.InkSecondary,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            titleCol.Children.Add(_reasonText);
            header.Children.Add(titleCol);
            root.Children.Add(header);

            // White inner comparison card
            Border compareCard = new Border
            {
                Background = ThemePalette.CardBg,
                BorderBrush = ThemePalette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 12)
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            AddInfoRow(grid, 0, "锁定基准", out _baselineText, ThemePalette.InkPrimary, new Thickness(0, 0, 0, 6));
            AddInfoRow(grid, 1, "异常状态", out _observedText, ThemePalette.AlertRed, new Thickness(0));

            compareCard.Child = grid;
            root.Children.Add(compareCard);

            // Live status pill
            _liveLockBannerBorder = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 14),
                Background = ThemePalette.AlertRedSoftBg,
                BorderBrush = ThemePalette.AlertRedSoftBorder,
                BorderThickness = new Thickness(1)
            };
            _liveLockBannerText = new TextBlock
            {
                FontSize = 11.5,
                Foreground = ThemePalette.AlertRed,
                TextWrapping = TextWrapping.Wrap
            };
            _liveLockBannerBorder.Child = _liveLockBannerText;
            root.Children.Add(_liveLockBannerBorder);

            // Bottom action buttons
            StackPanel actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Button mainBtn = UiFactory.CreatePillButton(
                "查看主窗口",
                ThemePalette.MutedBg,
                ThemePalette.MutedHover,
                null,
                ThemePalette.InkPrimary,
                12,
                new Thickness(14, 7, 14, 7),
                9);
            mainBtn.Margin = new Thickness(0, 0, 8, 0);
            mainBtn.Click += delegate
            {
                if (_openMainAction != null) _openMainAction();
                this.Close();
            };

            Button okBtn = UiFactory.CreatePillButton(
                "知道了",
                ThemePalette.ClaudeOrange,
                ThemePalette.ClaudeOrangeHover,
                null,
                Brushes.White,
                12,
                new Thickness(18, 7, 18, 7),
                9);
            okBtn.Click += delegate { this.Close(); };

            actions.Children.Add(mainBtn);
            actions.Children.Add(okBtn);
            root.Children.Add(actions);

            outer.Child = root;
            this.Content = outer;
        }

        private static void AddInfoRow(Grid grid, int row, string label, out TextBlock valueBlock, Brush fg, Thickness margin)
        {
            TextBlock lbl = new TextBlock
            {
                Text = label,
                Foreground = ThemePalette.InkTertiary,
                FontSize = 12,
                Margin = margin,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(lbl, row);
            Grid.SetColumn(lbl, 0);
            grid.Children.Add(lbl);

            valueBlock = new TextBlock
            {
                Foreground = fg,
                FontFamily = ThemePalette.MonoFont,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Margin = margin,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(valueBlock, row);
            Grid.SetColumn(valueBlock, 1);
            grid.Children.Add(valueBlock);
        }

        public void UpdateAlertContent(EmergencyAlertEventArgs args)
        {
            if (args == null) return;
            string killPrefix = args.KilledProcessCount > 0
                ? string.Format("已清理 {0} 个进程 · ", args.KilledProcessCount)
                : "";
            _reasonText.Text = killPrefix + args.Reason;
            _baselineText.Text = args.BaselineDescription ?? "-";
            _observedText.Text = args.ObservedDescription ?? "-";
            RefreshLiveLockBanner();
        }

        private void OnCoordinatorStateChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(RefreshLiveLockBanner));
        }

        private void RefreshLiveLockBanner()
        {
            GuardState st = _coordinator.State;
            ProbeResult p = _coordinator.LastProbe;
            if (st == GuardState.ArmedSafe)
            {
                _liveLockBannerBorder.Background = ThemePalette.ClaudeOrangeSoftBg;
                _liveLockBannerBorder.BorderBrush = ThemePalette.ClaudeOrangeSoftBorder;
                _liveLockBannerText.Foreground = ThemePalette.ClaudeOrangeHover;
                string ipInfo = (p != null && p.Success) ? p.FormattedIpAndLoc : "目标基准";
                _liveLockBannerText.Text = "出口已恢复正常 (" + ipInfo + ")，防误开封锁已自动解除";
            }
            else if (st == GuardState.TrippedLocked)
            {
                _liveLockBannerBorder.Background = ThemePalette.AlertRedSoftBg;
                _liveLockBannerBorder.BorderBrush = ThemePalette.AlertRedSoftBorder;
                _liveLockBannerText.Foreground = ThemePalette.AlertRed;
                _liveLockBannerText.Text = "防误开封锁中：出口 IP 恢复合规前将持续阻止 Claude 启动";
            }
            else
            {
                _liveLockBannerBorder.Background = ThemePalette.MutedBg;
                _liveLockBannerBorder.BorderBrush = ThemePalette.WindowBorder;
                _liveLockBannerText.Foreground = ThemePalette.InkSecondary;
                _liveLockBannerText.Text = "实时守护当前已关闭";
            }
        }
    }
}
