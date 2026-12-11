using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace ClaudeIPGuard
{
    public static class ThemePalette
    {
        // Canvas & Surfaces (Soft Warm Alabaster + Crisp Paper Cards)
        public static readonly SolidColorBrush CanvasBg = Brush("#FAF8F5");
        public static readonly SolidColorBrush WindowBorder = Brush("#E5E0D6");
        public static readonly SolidColorBrush CardBg = Brush("#FFFFFF");
        public static readonly SolidColorBrush CardBorder = Brush("#ECE7DF");
        public static readonly SolidColorBrush Divider = Brush("#F2EFE9");
        public static readonly SolidColorBrush MutedBg = Brush("#F2EFE9");
        public static readonly SolidColorBrush MutedHover = Brush("#E8E3DA");
        public static readonly SolidColorBrush InputBg = Brush("#FAF8F5");

        // Typography
        public static readonly SolidColorBrush InkPrimary = Brush("#1C1B18");
        public static readonly SolidColorBrush InkSecondary = Brush("#78736A");
        public static readonly SolidColorBrush InkTertiary = Brush("#A6A096");

        // Signature Claude Coral-Terracotta Orange
        public const string ClaudeOrangeHex = "#D97757";
        public const string ClaudeOrangeHoverHex = "#C66343";
        public static readonly SolidColorBrush ClaudeOrange = Brush("#D97757");
        public static readonly SolidColorBrush ClaudeOrangeHover = Brush("#C66343");
        public static readonly SolidColorBrush ClaudeOrangeSoftBg = Brush("#FDF2EE");
        public static readonly SolidColorBrush ClaudeOrangeSoftBorder = Brush("#F5D5C9");
        public static readonly SolidColorBrush ClaudeOrangeHalo = Brush("#33D97757");

        // Alert / Tripped Crimson
        public static readonly SolidColorBrush AlertRed = Brush("#C93B3B");
        public static readonly SolidColorBrush AlertRedHover = Brush("#B32F2F");
        public static readonly SolidColorBrush AlertRedSoftBg = Brush("#FDF2F2");
        public static readonly SolidColorBrush AlertRedSoftBorder = Brush("#F5D0D0");
        public static readonly SolidColorBrush AlertRedHalo = Brush("#2EC93B3B");

        public static readonly FontFamily BaseFont = new FontFamily("Microsoft YaHei UI");
        public static readonly FontFamily MonoFont = new FontFamily("Consolas, Microsoft YaHei UI");

        public static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        public static Color ColorFromHex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
    }

    public static class VectorIcons
    {
        // Clean 24x24 geometric vector line paths (zero emojis!)
        public const string ShieldIdle = "M 12,2.5 L 4.5,5.8 L 4.5,11.5 C 4.5,16.8 7.7,20.9 12,22.3 C 16.3,20.9 19.5,16.8 19.5,11.5 L 19.5,5.8 Z";
        public const string ShieldCheck = "M 12,2.5 L 4.5,5.8 L 4.5,11.5 C 4.5,16.8 7.7,20.9 12,22.3 C 16.3,20.9 19.5,16.8 19.5,11.5 L 19.5,5.8 Z M 8.8,12.3 L 11.1,14.6 L 15.5,10.0";
        public const string ShieldAlert = "M 12,2.5 L 4.5,5.8 L 4.5,11.5 C 4.5,16.8 7.7,20.9 12,22.3 C 16.3,20.9 19.5,16.8 19.5,11.5 L 19.5,5.8 Z M 12,8.2 L 12,13.2 M 12,16.5 L 12.02,16.5";
        public const string PowerGlyph = "M 12,3.5 L 12,11.5 M 7.2,6.2 A 7.2,7.2 0 1 0 16.8,6.2";
        public const string Gear = "M 12,8.8 A 3.2,3.2 0 1 0 12,15.2 A 3.2,3.2 0 1 0 12,8.8 M 19.4,15 A 1.65,1.65 0 0 0 19.7,16.8 L 19.8,16.9 A 2,2 0 0 1 17,19.7 L 16.9,19.6 A 1.65,1.65 0 0 0 15.1,19.3 A 1.65,1.65 0 0 0 14,20.8 L 14,21 A 2,2 0 0 1 10,21 L 10,20.9 A 1.65,1.65 0 0 0 8.9,19.4 A 1.65,1.65 0 0 0 7.1,19.7 L 7,19.8 A 2,2 0 0 1 4.2,17 L 4.3,16.9 A 1.65,1.65 0 0 0 4.6,15.1 A 1.65,1.65 0 0 0 3.1,14 L 3,14 A 2,2 0 0 1 3,10 L 3.1,10 A 1.65,1.65 0 0 0 4.6,8.9 A 1.65,1.65 0 0 0 4.3,7.1 L 4.2,7 A 2,2 0 0 1 7,4.2 L 7.1,4.3 A 1.65,1.65 0 0 0 8.9,4.6 L 9,4.6 A 1.65,1.65 0 0 0 10,3.1 L 10,3 A 2,2 0 0 1 14,3 L 14,3.1 A 1.65,1.65 0 0 0 15,4.6 A 1.65,1.65 0 0 0 16.8,4.3 L 16.9,4.2 A 2,2 0 0 1 19.7,7 L 19.6,7.1 A 1.65,1.65 0 0 0 19.3,8.9 L 19.3,9 A 1.65,1.65 0 0 0 20.8,10 L 21,10 A 2,2 0 0 1 21,14 L 20.9,14 A 1.65,1.65 0 0 0 19.4,15 Z";
        public const string ArrowLeft = "M 19,12 L 5,12 M 11.5,5.5 L 5,12 L 11.5,18.5";
        public const string MinimizeLine = "M 6,12 L 18,12";
        public const string CloseCross = "M 6.5,6.5 L 17.5,17.5 M 17.5,6.5 L 6.5,17.5";
        public const string Pencil = "M 16.5,3.8 L 20.2,7.5 L 8.2,19.5 L 4,20 L 4.5,15.8 Z";
        public const string Refresh = "M 20,11 A 8.1,8.1 0 0 0 5.5,7 M 5,4 L 5,7.5 L 8.5,7.5 M 4,13 A 8.1,8.1 0 0 0 18.5,17 M 19,20 L 19,16.5 L 15.5,16.5";
        public const string ChevronRight = "M 9.5,6 L 15.5,12 L 9.5,18";
        public const string LaunchArrow = "M 7,17 L 17,7 M 9,7 L 17,7 L 17,15";

        public static FrameworkElement CreateStrokeIcon(string pathData, double size, Brush strokeBrush, double strokeThickness)
        {
            Viewbox vb = new Viewbox
            {
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            Canvas canvas = new Canvas { Width = 24, Height = 24 };
            Path p = new Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = strokeBrush,
                StrokeThickness = strokeThickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            canvas.Children.Add(p);
            vb.Child = canvas;
            return vb;
        }
    }

    /// <summary>
    /// Sleek iOS / Claude style pill sliding ToggleSwitch painted with Claude Orange when checked.
    /// </summary>
    public class ClaudeToggleSwitch : Border
    {
        private readonly Border _knob;
        private bool _isChecked;
        public event EventHandler Toggled;

        public ClaudeToggleSwitch(bool initialChecked)
        {
            this.Width = 40;
            this.Height = 22;
            this.CornerRadius = new CornerRadius(11);
            this.Cursor = Cursors.Hand;
            this.VerticalAlignment = VerticalAlignment.Center;

            _knob = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Background = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransform = new TranslateTransform(2, 0)
            };

            this.Child = _knob;
            _isChecked = initialChecked;
            ApplyStateInstant();

            this.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                this.IsChecked = !_isChecked;
                EventHandler h = Toggled;
                if (h != null) h(this, EventArgs.Empty);
            };
        }

        public bool IsChecked
        {
            get { return _isChecked; }
            set
            {
                if (_isChecked == value) return;
                _isChecked = value;
                AnimateState();
            }
        }

        public void SetSilent(bool value)
        {
            _isChecked = value;
            ApplyStateInstant();
        }

        private void ApplyStateInstant()
        {
            this.Background = _isChecked ? ThemePalette.ClaudeOrange : ThemePalette.Brush("#DDD7CD");
            TranslateTransform tt = _knob.RenderTransform as TranslateTransform;
            if (tt != null)
            {
                tt.X = _isChecked ? 20 : 2;
            }
        }

        private void AnimateState()
        {
            this.Background = _isChecked ? ThemePalette.ClaudeOrange : ThemePalette.Brush("#DDD7CD");
            TranslateTransform tt = _knob.RenderTransform as TranslateTransform;
            if (tt != null)
            {
                DoubleAnimation anim = new DoubleAnimation
                {
                    To = _isChecked ? 20 : 2,
                    Duration = TimeSpan.FromMilliseconds(140),
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                tt.BeginAnimation(TranslateTransform.XProperty, anim);
            }
        }
    }

    /// <summary>
    /// Minimalist warm capsule pill selector with Claude-Orange active state.
    /// </summary>
    public class WarmPillSelector : Border
    {
        private readonly List<Button> _buttons = new List<Button>();
        private readonly List<int> _values = new List<int>();
        private int _selectedValue;
        public event EventHandler SelectionChanged;

        public WarmPillSelector(string[] labels, int[] values, int initialValue)
        {
            this.Background = ThemePalette.MutedBg;
            this.CornerRadius = new CornerRadius(9);
            this.Padding = new Thickness(3);

            Grid grid = new Grid();
            for (int i = 0; i < labels.Length; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                int val = values[i];
                Button btn = CreateSegmentButton(labels[i]);
                if (i > 0) btn.Margin = new Thickness(2, 0, 0, 0);
                btn.Click += delegate
                {
                    if (_selectedValue != val)
                    {
                        _selectedValue = val;
                        RefreshVisuals();
                        EventHandler h = SelectionChanged;
                        if (h != null) h(this, EventArgs.Empty);
                    }
                };
                Grid.SetColumn(btn, i);
                grid.Children.Add(btn);
                _buttons.Add(btn);
                _values.Add(val);
            }

            this.Child = grid;
            _selectedValue = initialValue;
            RefreshVisuals();
        }

        public int SelectedValue
        {
            get { return _selectedValue; }
            set
            {
                _selectedValue = value;
                RefreshVisuals();
            }
        }

        private void RefreshVisuals()
        {
            for (int i = 0; i < _buttons.Count; i++)
            {
                bool active = (_values[i] == _selectedValue);
                Button b = _buttons[i];
                if (active)
                {
                    b.Background = ThemePalette.ClaudeOrange;
                    b.Foreground = Brushes.White;
                    b.FontWeight = FontWeights.SemiBold;
                }
                else
                {
                    b.Background = Brushes.Transparent;
                    b.Foreground = ThemePalette.InkSecondary;
                    b.FontWeight = FontWeights.Normal;
                }
            }
        }

        private static Button CreateSegmentButton(string text)
        {
            Button btn = new Button
            {
                Content = text,
                Cursor = Cursors.Hand,
                FontFamily = ThemePalette.BaseFont,
                FontSize = 12,
                Padding = new Thickness(8, 5, 8, 5),
                BorderThickness = new Thickness(0)
            };

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);

            ControlTemplate ct = new ControlTemplate(typeof(Button));
            ct.VisualTree = border;
            btn.Template = ct;
            return btn;
        }
    }

    public static class UiFactory
    {
        public static Button CreateIconButton(string pathData, double iconSize, Brush strokeBrush, string tooltip)
        {
            Button btn = new Button
            {
                Width = 28,
                Height = 28,
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = tooltip,
                Content = VectorIcons.CreateStrokeIcon(pathData, iconSize, strokeBrush, 1.75)
            };

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "Bd";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);

            ControlTemplate ct = new ControlTemplate(typeof(Button));
            ct.VisualTree = border;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, ThemePalette.MutedBg, "Bd"));
            ct.Triggers.Add(hover);

            btn.Template = ct;
            return btn;
        }

        public static Button CreatePillButton(
            object content,
            Brush bg,
            Brush hoverBg,
            Brush borderBrush,
            Brush fg,
            double fontSize,
            Thickness padding,
            double radius)
        {
            Button btn = new Button
            {
                Content = content,
                Cursor = Cursors.Hand,
                FontFamily = ThemePalette.BaseFont,
                FontSize = fontSize,
                FontWeight = FontWeights.SemiBold,
                Foreground = fg,
                Background = bg,
                BorderBrush = borderBrush,
                BorderThickness = borderBrush == null ? new Thickness(0) : new Thickness(1),
                Padding = padding
            };

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "Bd";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);

            ControlTemplate ct = new ControlTemplate(typeof(Button));
            ct.VisualTree = border;

            if (hoverBg != null)
            {
                Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "Bd"));
                ct.Triggers.Add(hover);
            }

            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
            ct.Triggers.Add(disabled);

            btn.Template = ct;
            return btn;
        }
    }
}
