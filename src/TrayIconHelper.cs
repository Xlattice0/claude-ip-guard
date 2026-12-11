using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ClaudeIPGuard
{
    public class TrayMenuWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private readonly GuardCoordinator _coordinator;
        private readonly Action _showMainAction;
        private readonly Func<System.Threading.Tasks.Task> _toggleGuardAction;
        private readonly Func<System.Threading.Tasks.Task> _safeLaunchAction;
        private readonly Action _exitAction;

        private Ellipse _statusDot;
        private TextBlock _statusTitleText;
        private TextBlock _statusIpText;
        private TextBlock _toggleLabelText;
        private Border _statusBadgeBorder;

        private DispatcherTimer _autoHideTimer;
        private DateTime _shownAtUtc;
        private bool _cursorEnteredMenu;

        public TrayMenuWindow(
            GuardCoordinator coordinator,
            Action showMainAction,
            Func<System.Threading.Tasks.Task> toggleGuardAction,
            Func<System.Threading.Tasks.Task> safeLaunchAction,
            Action exitAction)
        {
            _coordinator = coordinator;
            _showMainAction = showMainAction;
            _toggleGuardAction = toggleGuardAction;
            _safeLaunchAction = safeLaunchAction;
            _exitAction = exitAction;

            this.Width = 248;
            this.SizeToContent = SizeToContent.Height;
            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;
            this.Background = System.Windows.Media.Brushes.Transparent;
            this.Topmost = true;
            this.ShowInTaskbar = false;
            this.ResizeMode = ResizeMode.NoResize;
            this.FontFamily = ThemePalette.BaseFont;

            BuildMenuTree();
            RefreshMenuState();

            this.Deactivated += delegate
            {
                HideMenuCleanly();
            };

            this.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    HideMenuCleanly();
                }
            };

            _autoHideTimer = new DispatcherTimer();
            _autoHideTimer.Interval = TimeSpan.FromMilliseconds(110);
            _autoHideTimer.Tick += OnAutoHideTick;
        }

        private void HideMenuCleanly()
        {
            if (_autoHideTimer != null) _autoHideTimer.Stop();
            if (this.IsVisible)
            {
                this.Hide();
            }
        }

        private void OnAutoHideTick(object sender, EventArgs e)
        {
            if (!this.IsVisible)
            {
                _autoHideTimer.Stop();
                return;
            }

            double scaleX = 1.0, scaleY = 1.0;
            GetDpiScale(out scaleX, out scaleY);

            System.Drawing.Point cur = Forms.Cursor.Position;
            double dipX = cur.X / scaleX;
            double dipY = cur.Y / scaleY;

            // Visible card bounds (excluding 12px outer shadow margin)
            double left = this.Left + 10;
            double top = this.Top + 10;
            double right = this.Left + this.ActualWidth - 10;
            double bottom = this.Top + this.ActualHeight - 10;

            bool inside = (dipX >= left && dipX <= right && dipY >= top && dipY <= bottom);
            if (inside)
            {
                _cursorEnteredMenu = true;
                return;
            }

            double dx = dipX < left ? (left - dipX) : (dipX > right ? (dipX - right) : 0);
            double dy = dipY < top ? (top - dipY) : (dipY > bottom ? (dipY - bottom) : 0);
            double distance = Math.Sqrt(dx * dx + dy * dy);

            double elapsedMs = (DateTime.UtcNow - _shownAtUtc).TotalMilliseconds;
            double dismissThreshold = _cursorEnteredMenu ? 42.0 : 95.0;

            if ((_cursorEnteredMenu && distance > dismissThreshold) ||
                (!_cursorEnteredMenu && elapsedMs > 550 && distance > dismissThreshold))
            {
                HideMenuCleanly();
            }
        }

        private void BuildMenuTree()
        {
            Border outer = new Border
            {
                Margin = new Thickness(12),
                CornerRadius = new CornerRadius(15),
                Background = ThemePalette.CanvasBg,
                BorderBrush = ThemePalette.WindowBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8),
                Effect = new DropShadowEffect
                {
                    Color = System.Windows.Media.Color.FromRgb(28, 27, 24),
                    BlurRadius = 20,
                    ShadowDepth = 4,
                    Opacity = 0.16
                }
            };

            StackPanel stack = new StackPanel();

            // Top Status Header Card
            _statusBadgeBorder = new Border
            {
                Background = ThemePalette.CardBg,
                BorderBrush = ThemePalette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };

            StackPanel statusCol = new StackPanel();
            StackPanel statusTopRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _statusDot = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = ThemePalette.InkTertiary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            };
            statusTopRow.Children.Add(_statusDot);

            _statusTitleText = new TextBlock
            {
                Text = "未开启守护",
                Foreground = ThemePalette.InkPrimary,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            statusTopRow.Children.Add(_statusTitleText);
            statusCol.Children.Add(statusTopRow);

            _statusIpText = new TextBlock
            {
                Text = "出口: 未探测",
                Foreground = ThemePalette.InkSecondary,
                FontFamily = ThemePalette.MonoFont,
                FontSize = 11,
                Margin = new Thickness(14, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            statusCol.Children.Add(_statusIpText);
            _statusBadgeBorder.Child = statusCol;
            stack.Children.Add(_statusBadgeBorder);

            // Menu Item 1: Open Main Window
            TextBlock openLbl;
            stack.Children.Add(CreateMenuRow(
                VectorIcons.ShieldIdle,
                "打开主控制台",
                ThemePalette.ClaudeOrange,
                ThemePalette.InkPrimary,
                ThemePalette.ClaudeOrangeSoftBg,
                out openLbl,
                delegate
                {
                    this.Hide();
                    if (_showMainAction != null) _showMainAction();
                }));

            // Menu Item 2: Toggle Guard
            stack.Children.Add(CreateMenuRow(
                VectorIcons.PowerGlyph,
                "开启实时守护",
                ThemePalette.ClaudeOrange,
                ThemePalette.InkPrimary,
                ThemePalette.ClaudeOrangeSoftBg,
                out _toggleLabelText,
                async delegate
                {
                    this.Hide();
                    if (_toggleGuardAction != null) await _toggleGuardAction();
                }));

            // Menu Item 3: Safe Launch Claude
            TextBlock launchLbl;
            stack.Children.Add(CreateMenuRow(
                VectorIcons.LaunchArrow,
                "安全启动 Claude",
                ThemePalette.ClaudeOrange,
                ThemePalette.InkPrimary,
                ThemePalette.ClaudeOrangeSoftBg,
                out launchLbl,
                async delegate
                {
                    this.Hide();
                    if (_safeLaunchAction != null) await _safeLaunchAction();
                }));

            // Divider
            stack.Children.Add(new Border
            {
                Height = 1,
                Background = ThemePalette.Divider,
                Margin = new Thickness(6, 5, 6, 5)
            });

            // Menu Item 4: Exit App
            TextBlock exitLbl;
            stack.Children.Add(CreateMenuRow(
                VectorIcons.CloseCross,
                "退出守护程序",
                ThemePalette.AlertRed,
                ThemePalette.AlertRed,
                ThemePalette.AlertRedSoftBg,
                out exitLbl,
                delegate
                {
                    this.Hide();
                    if (_exitAction != null) _exitAction();
                }));

            outer.Child = stack;
            this.Content = outer;
        }

        private static Border CreateMenuRow(
            string iconPath,
            string label,
            System.Windows.Media.Brush iconColor,
            System.Windows.Media.Brush textColor,
            System.Windows.Media.Brush hoverBg,
            out TextBlock labelControl,
            Action onClick)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = System.Windows.Media.Brushes.Transparent,
                Padding = new Thickness(10, 7, 10, 7),
                Cursor = Cursors.Hand
            };

            StackPanel content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            FrameworkElement icon = VectorIcons.CreateStrokeIcon(iconPath, 13.5, iconColor, 1.85);
            icon.Margin = new Thickness(0, 0, 9, 0);
            content.Children.Add(icon);

            labelControl = new TextBlock
            {
                Text = label,
                Foreground = textColor,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(labelControl);
            row.Child = content;

            row.MouseEnter += delegate { row.Background = hoverBg; };
            row.MouseLeave += delegate { row.Background = System.Windows.Media.Brushes.Transparent; };
            row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };

            return row;
        }

        public void RefreshMenuState()
        {
            GuardState st = _coordinator.State;
            ProbeResult probe = _coordinator.LastProbe;
            string ipText = (probe != null && probe.Success) ? probe.FormattedIpAndLoc : "未探测";

            if (st == GuardState.ArmedSafe)
            {
                _statusDot.Fill = ThemePalette.ClaudeOrange;
                _statusTitleText.Text = "正在实时守护";
                _statusTitleText.Foreground = ThemePalette.InkPrimary;
                _statusIpText.Text = ipText;
                _toggleLabelText.Text = "停止实时守护";
            }
            else if (st == GuardState.TrippedLocked)
            {
                _statusDot.Fill = ThemePalette.AlertRed;
                _statusTitleText.Text = "异常已熔断封锁";
                _statusTitleText.Foreground = ThemePalette.AlertRed;
                _statusIpText.Text = "拦截 Claude 运行中";
                _toggleLabelText.Text = "停止守护并解除封锁";
            }
            else
            {
                _statusDot.Fill = ThemePalette.InkTertiary;
                _statusTitleText.Text = "未开启守护";
                _statusTitleText.Foreground = ThemePalette.InkSecondary;
                _statusIpText.Text = ipText;
                _toggleLabelText.Text = "开启实时守护";
            }
        }

        private void GetDpiScale(out double scaleX, out double scaleY)
        {
            scaleX = 1.0;
            scaleY = 1.0;
            try
            {
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    scaleX = src.CompositionTarget.TransformToDevice.M11;
                    scaleY = src.CompositionTarget.TransformToDevice.M22;
                }
                else if (Application.Current != null && Application.Current.MainWindow != null)
                {
                    PresentationSource mainSrc = PresentationSource.FromVisual(Application.Current.MainWindow);
                    if (mainSrc != null && mainSrc.CompositionTarget != null)
                    {
                        scaleX = mainSrc.CompositionTarget.TransformToDevice.M11;
                        scaleY = mainSrc.CompositionTarget.TransformToDevice.M22;
                    }
                }
            }
            catch
            {
            }
        }

        public void ShowAtCursor()
        {
            RefreshMenuState();

            this.UpdateLayout();
            double popupW = this.ActualWidth > 10 ? this.ActualWidth : 248;
            double popupH = this.ActualHeight > 10 ? this.ActualHeight : 230;

            System.Drawing.Point cursor = Forms.Cursor.Position;
            double scaleX, scaleY;
            GetDpiScale(out scaleX, out scaleY);

            double dipX = cursor.X / scaleX;
            double dipY = cursor.Y / scaleY;

            Rect work = SystemParameters.WorkArea;
            double targetLeft = dipX - popupW + 18;
            double targetTop = dipY - popupH + 8;

            if (targetLeft + popupW > work.Right - 4) targetLeft = work.Right - popupW - 4;
            if (targetLeft < work.Left + 4) targetLeft = work.Left + 4;
            if (targetTop < work.Top + 4) targetTop = dipY + 8;
            if (targetTop + popupH > work.Bottom - 4) targetTop = work.Bottom - popupH - 4;

            this.Left = targetLeft;
            this.Top = targetTop;
            _cursorEnteredMenu = false;
            _shownAtUtc = DateTime.UtcNow;

            this.Show();
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
            }
            catch
            {
            }
            this.Activate();
            this.Focus();
            _autoHideTimer.Start();
        }
    }

    public class TrayManager : IDisposable
    {
        private readonly GuardCoordinator _coordinator;
        private readonly Action _showMainWindowAction;
        private readonly Action _exitApplicationAction;
        private readonly Func<System.Threading.Tasks.Task> _toggleGuardAction;
        private readonly Func<System.Threading.Tasks.Task> _safeLaunchAction;

        private Forms.NotifyIcon _notifyIcon;
        private TrayMenuWindow _customMenuWindow;
        private Icon _trayAppIcon;
        private ImageSource _wpfAppIcon;

        public TrayManager(
            GuardCoordinator coordinator,
            Action showMainWindowAction,
            Func<System.Threading.Tasks.Task> toggleGuardAction,
            Func<System.Threading.Tasks.Task> safeLaunchAction,
            Action exitApplicationAction)
        {
            _coordinator = coordinator;
            _showMainWindowAction = showMainWindowAction;
            _toggleGuardAction = toggleGuardAction;
            _safeLaunchAction = safeLaunchAction;
            _exitApplicationAction = exitApplicationAction;

            LoadUnifiedAppIcons(out _trayAppIcon, out _wpfAppIcon);
            _customMenuWindow = new TrayMenuWindow(
                _coordinator,
                _showMainWindowAction,
                _toggleGuardAction,
                _safeLaunchAction,
                _exitApplicationAction);

            InitializeNotifyIcon();
            UpdateTrayState();
        }

        public ImageSource WindowIcon
        {
            get { return _wpfAppIcon; }
        }

        public TrayMenuWindow CustomMenuWindow
        {
            get { return _customMenuWindow; }
        }

        public static void LoadUnifiedAppIcons(out Icon trayIcon, out ImageSource wpfIcon)
        {
            trayIcon = null;
            wpfIcon = null;

            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream resStream = asm.GetManifestResourceStream("ClaudeIPGuard.app_icon.ico"))
                {
                    if (resStream != null)
                    {
                        byte[] icoBytes;
                        using (MemoryStream ms = new MemoryStream())
                        {
                            resStream.CopyTo(ms);
                            icoBytes = ms.ToArray();
                        }

                        using (MemoryStream trayMs = new MemoryStream(icoBytes))
                        {
                            trayIcon = new Icon(trayMs, new System.Drawing.Size(32, 32));
                        }

                        using (MemoryStream wpfMs = new MemoryStream(icoBytes))
                        {
                            IconBitmapDecoder decoder = new IconBitmapDecoder(
                                wpfMs,
                                BitmapCreateOptions.PreservePixelFormat,
                                BitmapCacheOption.OnLoad);

                            BitmapFrame bestFrame = null;
                            int maxWidth = -1;
                            for (int i = 0; i < decoder.Frames.Count; i++)
                            {
                                BitmapFrame f = decoder.Frames[i];
                                if (f.PixelWidth > maxWidth)
                                {
                                    maxWidth = f.PixelWidth;
                                    bestFrame = f;
                                }
                            }

                            if (bestFrame != null)
                            {
                                bestFrame.Freeze();
                                wpfIcon = bestFrame;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            if (trayIcon == null)
            {
                try
                {
                    trayIcon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                }
                catch
                {
                    trayIcon = SystemIcons.Shield;
                }
            }
        }

        private void InitializeNotifyIcon()
        {
            _notifyIcon = new Forms.NotifyIcon();
            _notifyIcon.Icon = _trayAppIcon;
            _notifyIcon.Text = "Claude IP 守护 - 未开启";
            _notifyIcon.Visible = true;

            _notifyIcon.MouseUp += delegate(object s, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Right)
                {
                    if (_customMenuWindow != null)
                    {
                        _customMenuWindow.ShowAtCursor();
                    }
                }
                else if (e.Button == Forms.MouseButtons.Left)
                {
                    _showMainWindowAction();
                }
            };
        }

        public void UpdateTrayState()
        {
            if (_notifyIcon == null) return;

            GuardState st = _coordinator.State;
            ProbeResult probe = _coordinator.LastProbe;
            string ipShort = (probe != null && probe.Success) ? probe.FormattedIpAndLoc : "未探测";

            if (st == GuardState.ArmedSafe)
            {
                SetTrayTooltipSafe("Claude IP 守护中\n出口: " + ipShort);
            }
            else if (st == GuardState.TrippedLocked)
            {
                SetTrayTooltipSafe("Claude IP 异常已熔断\n防误开封锁生效中");
            }
            else
            {
                SetTrayTooltipSafe("Claude IP 守护 - 未开启");
            }

            if (_customMenuWindow != null && _customMenuWindow.IsVisible)
            {
                _customMenuWindow.RefreshMenuState();
            }
        }

        public void ShowBalloonTip(string title, string message, Forms.ToolTipIcon iconType)
        {
            if (_notifyIcon == null) return;
            try
            {
                _notifyIcon.ShowBalloonTip(3000, title, message, iconType);
            }
            catch
            {
            }
        }

        private void SetTrayTooltipSafe(string text)
        {
            if (text.Length >= 63)
            {
                text = text.Substring(0, 62);
            }
            _notifyIcon.Text = text;
        }

        public void Dispose()
        {
            if (_customMenuWindow != null)
            {
                try { _customMenuWindow.Close(); } catch { }
                _customMenuWindow = null;
            }
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }
            if (_trayAppIcon != null)
            {
                _trayAppIcon.Dispose();
                _trayAppIcon = null;
            }
        }
    }
}
