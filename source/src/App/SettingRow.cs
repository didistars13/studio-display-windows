using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Gaffer.Settings;

namespace Gaffer.App
{
    /// <summary>
    /// Turns a <see cref="SettingDescriptor"/> into a row of controls. One builder per kind, looked
    /// up by type, so a new kind means registering a builder rather than extending a switch.
    /// </summary>
    public sealed class SettingRow
    {
        /// <summary>
        /// Least width reserved for a setting's control. The column sizes to its content beyond
        /// that, so a row of choice chips is never clipped, while sliders still line up because
        /// they ask for a fixed width of their own.
        /// </summary>
        private const double ControlColumn = 190;

        private const double SliderWidth = 148;

        private static readonly Dictionary<Type, Func<SettingRow, SettingDescriptor, FrameworkElement>> Builders =
            new Dictionary<Type, Func<SettingRow, SettingDescriptor, FrameworkElement>>
            {
                { typeof(ToggleSetting), (row, s) => row.BuildToggle((ToggleSetting)s) },
                { typeof(NumberSetting), (row, s) => row.BuildNumber((NumberSetting)s) },
                { typeof(ChoiceSetting), (row, s) => row.BuildChoice((ChoiceSetting)s) },
                { typeof(TextSetting), (row, s) => row.BuildText((TextSetting)s) },
                { typeof(HotkeySetting), (row, s) => row.BuildHotkey((HotkeySetting)s) },
                { typeof(ActionSetting), (row, s) => row.BuildAction((ActionSetting)s) }
            };

        private readonly Theme _theme;
        private readonly Action _changed;

        private SettingRow(Theme theme, Action changed)
        {
            _theme = theme;
            _changed = changed;
        }

        /// <summary>
        /// Builds the row for a setting, or null if its kind has no builder - which can only happen
        /// for a kind added to the model and not yet to the window.
        /// </summary>
        public static FrameworkElement Create(SettingDescriptor setting, Theme theme, Action changed)
        {
            if (setting == null) throw new ArgumentNullException("setting");

            Func<SettingRow, SettingDescriptor, FrameworkElement> builder;
            if (!Builders.TryGetValue(setting.GetType(), out builder))
                return null;

            var row = new SettingRow(theme, changed);
            FrameworkElement control = builder(row, setting);

            bool available = setting.IsAvailable;
            control.IsEnabled = available;
            control.Opacity = available ? 1.0 : 0.4;

            return row.Compose(setting, control);
        }

        /// <summary>Label and help text on the left, the control itself on the right.</summary>
        private FrameworkElement Compose(SettingDescriptor setting, FrameworkElement control)
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock
            {
                Text = setting.Label,
                FontSize = 12.5,
                Foreground = new SolidColorBrush(_theme.Foreground),
                TextWrapping = TextWrapping.Wrap
            });

            if (!string.IsNullOrEmpty(setting.Description))
            {
                text.Children.Add(new TextBlock
                {
                    Text = setting.Description,
                    FontSize = 11,
                    Margin = new Thickness(0, 2, 12, 0),
                    Foreground = new SolidColorBrush(_theme.Muted),
                    TextWrapping = TextWrapping.Wrap
                });
            }

            control.MinWidth = ControlColumn;

            var grid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(text, 0);
            Grid.SetColumn(control, 1);
            grid.Children.Add(text);
            grid.Children.Add(control);
            return grid;
        }

        private FrameworkElement BuildToggle(ToggleSetting setting)
        {
            var toggle = new ToggleSwitch
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                OnBrush = new SolidColorBrush(_theme.Accent),
                OffBrush = new SolidColorBrush(_theme.TrackBackground),
                OnKnobBrush = new SolidColorBrush(_theme.AccentForeground),
                OffKnobBrush = new SolidColorBrush(_theme.Muted),
                BorderBrush = new SolidColorBrush(_theme.Muted)
            };
            AutomationProperties.SetName(toggle, setting.Label);
            toggle.InitialiseState(setting.Read());
            toggle.Toggled += (s, e) =>
            {
                setting.Write(toggle.IsOn);
                Notify();
            };
            return toggle;
        }

        private FrameworkElement BuildNumber(NumberSetting setting)
        {
            var slider = new SliderTrack
            {
                Width = SliderWidth,
                Step = setting.Step / (setting.Maximum - setting.Minimum),
                VerticalAlignment = VerticalAlignment.Center,
                FillBrush = new SolidColorBrush(_theme.Accent),
                TrackBrush = new SolidColorBrush(_theme.TrackBackground),
                ThumbBrush = new SolidColorBrush(_theme.IsDark ? Color.FromRgb(0x45, 0x45, 0x45) : Colors.White),
                ThumbBorderBrush = new SolidColorBrush(_theme.Border)
            };
            AutomationProperties.SetName(slider, setting.Label);

            var readout = new TextBlock
            {
                FontSize = 11.5,
                MinWidth = 62,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(_theme.Muted)
            };

            bool updating = false;
            Action refresh = () =>
            {
                updating = true;
                slider.AnimateTo(setting.ToFraction(setting.Read()), TimeSpan.Zero);
                updating = false;
                readout.Text = Format(setting);
            };

            slider.ValueChanged += (s, e) =>
            {
                if (updating)
                    return;
                setting.Write(setting.FromFraction(e.Value));
                readout.Text = Format(setting);
                Notify();
            };

            refresh();

            var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Right };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(slider, 0);
            Grid.SetColumn(readout, 1);
            grid.Children.Add(slider);
            grid.Children.Add(readout);
            return grid;
        }

        private static string Format(NumberSetting setting)
        {
            string text = setting.Read().ToString(setting.Format, CultureInfo.CurrentCulture);
            return string.IsNullOrEmpty(setting.Unit) ? text : text + " " + setting.Unit;
        }

        private FrameworkElement BuildChoice(ChoiceSetting setting)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            var chips = new List<ChipButton>();
            foreach (SettingChoice choice in setting.Choices)
            {
                SettingChoice captured = choice;
                var chip = new ChipButton(choice.Label) { Margin = new Thickness(4, 0, 0, 0) };
                chip.IsSelected = string.Equals(setting.Read(), choice.Value, StringComparison.OrdinalIgnoreCase);
                chip.ApplyTheme(_theme);
                chip.Clicked += (s, e) =>
                {
                    setting.Write(captured.Value);
                    foreach (ChipButton other in chips)
                        other.IsSelected = ReferenceEquals(other, chip);
                    Notify();
                };
                chips.Add(chip);
                row.Children.Add(chip);
            }
            return row;
        }

        private FrameworkElement BuildText(TextSetting setting)
        {
            TextBox box = ThemedTextBox();
            box.Text = setting.Read() ?? string.Empty;
            AutomationProperties.SetName(box, setting.Label);
            if (!string.IsNullOrEmpty(setting.Placeholder))
                box.ToolTip = "e.g. " + setting.Placeholder;

            Action commit = () =>
            {
                string value = box.Text.Trim();
                if (!setting.Accepts(value))
                {
                    // Refuse rather than store something the app cannot parse; the border says so.
                    box.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0x5A, 0x4B));
                    return;
                }
                box.BorderBrush = new SolidColorBrush(_theme.Border);
                setting.Write(value);
                Notify();
            };

            box.LostFocus += (s, e) => commit();
            box.KeyDown += (s, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Enter)
                    return;
                commit();
                e.Handled = true;
            };
            return box;
        }

        private FrameworkElement BuildHotkey(HotkeySetting setting)
        {
            var box = new HotkeyBox(_theme)
            {
                Gesture = setting.Read(),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(box, setting.Label);
            box.Captured += (s, e) =>
            {
                setting.Write(box.Gesture);
                Notify();
            };
            return box;
        }

        private FrameworkElement BuildAction(ActionSetting setting)
        {
            var chip = new ChipButton(setting.ButtonText)
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0)
            };
            chip.ApplyTheme(_theme);
            chip.Clicked += (s, e) =>
            {
                setting.Invoke();
                Notify();
            };
            return chip;
        }

        private TextBox ThemedTextBox()
        {
            return new TextBox
            {
                FontSize = 11.5,
                Width = ControlColumn,
                Padding = new Thickness(7, 4, 7, 5),
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(_theme.TrackBackground),
                Foreground = new SolidColorBrush(_theme.Foreground),
                BorderBrush = new SolidColorBrush(_theme.Border),
                BorderThickness = new Thickness(1),
                CaretBrush = new SolidColorBrush(_theme.Foreground)
            };
        }

        private void Notify()
        {
            if (_changed != null)
                _changed();
        }
    }
}
