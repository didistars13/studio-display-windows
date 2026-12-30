using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Gaffer.Settings;

namespace Gaffer.App
{
    /// <summary>
    /// The settings window: a sidebar of pages and a scrolling pane of grouped rows, built from
    /// <see cref="SettingsCatalogue"/>.
    ///
    /// Standard window chrome, not custom: a settings window should snap, resize and Alt-Tab like
    /// any other. Changes apply as they are made and there is no OK button - all of them are
    /// reversible, several want to be seen taking effect while dragged, and a modal commit step
    /// would contradict the panel's live behaviour.
    /// </summary>
    public sealed class SettingsWindow : Window
    {
        private const double NavigationWidth = 176;

        private readonly IList<SettingPage> _pages;
        private readonly StackPanel _navigation;
        private readonly ScrollViewer _scroller;
        private readonly StackPanel _content;
        private readonly TextBlock _footer;
        private readonly List<Border> _navigationItems = new List<Border>();

        private Theme _theme;
        private int _selected;

        public SettingsWindow(Theme theme, IList<SettingPage> pages)
        {
            if (pages == null || pages.Count == 0) throw new ArgumentException("pages");

            _theme = theme;
            _pages = pages;

            Title = AppPaths.ProductName + " settings";
            Icon = AppIconSource.Get();
            Width = 720;
            Height = 560;
            MinWidth = 560;
            MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            SetValue(TextElement.FontFamilyProperty, new FontFamily("Segoe UI Variable Text, Segoe UI"));

            _navigation = new StackPanel { Margin = new Thickness(8, 12, 8, 12) };
            _content = new StackPanel { Margin = new Thickness(22, 16, 22, 22) };
            _scroller = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _content,
                Focusable = false
            };
            _footer = new TextBlock { FontSize = 11, Margin = new Thickness(22, 0, 22, 12) };

            Content = BuildLayout();
            BuildNavigation();
            ApplyTheme(theme);
            Select(0);

            PreviewKeyDown += OnPreviewKeyDown;
        }

        /// <summary>Raised after any setting is written, so the app can persist and re-apply.</summary>
        public event EventHandler Changed;

        public void ApplyTheme(Theme theme)
        {
            _theme = theme;
            Background = new SolidColorBrush(theme.SurfaceOpaque);
            _footer.Foreground = new SolidColorBrush(theme.Muted);

            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
                WindowEffects.UseDarkFrame(handle, theme.IsDark);

            BuildNavigation();
            Select(_selected);
        }

        /// <summary>Rebuilds the visible page, for when a change makes another setting available.</summary>
        public void Refresh()
        {
            Select(_selected);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr handle = new WindowInteropHelper(this).Handle;
            WindowEffects.UseDarkFrame(handle, _theme.IsDark);
            WindowEffects.UseRoundedCorners(handle);
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // One window, reopened rather than rebuilt, so the chosen page survives being closed.
            e.Cancel = true;
            Hide();
        }

        private FrameworkElement BuildLayout()
        {
            var sidebar = new Border
            {
                Width = NavigationWidth,
                Child = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = _navigation,
                    Focusable = false
                }
            };

            var right = new Grid();
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(_scroller, 0);
            Grid.SetRow(_footer, 1);
            right.Children.Add(_scroller);
            right.Children.Add(_footer);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(sidebar, 0);
            Grid.SetColumn(right, 1);
            grid.Children.Add(sidebar);
            grid.Children.Add(right);
            return grid;
        }

        private void BuildNavigation()
        {
            _navigation.Children.Clear();
            _navigationItems.Clear();

            for (int i = 0; i < _pages.Count; i++)
            {
                int index = i;
                var label = new TextBlock
                {
                    Text = _pages[i].Title,
                    FontSize = 12.5,
                    Foreground = new SolidColorBrush(_theme.Foreground)
                };
                var item = new Border
                {
                    Child = label,
                    Padding = new Thickness(11, 7, 11, 8),
                    Margin = new Thickness(0, 1, 0, 1),
                    CornerRadius = new CornerRadius(4),
                    Cursor = Cursors.Hand,
                    Background = Brushes.Transparent
                };
                item.MouseLeftButtonUp += (s, e) => Select(index);
                _navigationItems.Add(item);
                _navigation.Children.Add(item);
            }
        }

        /// <summary>Opens the page with this title; used for the off-screen picture of one page.</summary>
        public bool ShowPage(string title)
        {
            for (int i = 0; i < _pages.Count; i++)
            {
                if (string.Equals(_pages[i].Title, title, StringComparison.OrdinalIgnoreCase))
                {
                    Select(i);
                    return true;
                }
            }
            return false;
        }

        private void Select(int index)
        {
            if (index < 0 || index >= _pages.Count)
                index = 0;
            _selected = index;

            for (int i = 0; i < _navigationItems.Count; i++)
            {
                bool current = i == index;
                _navigationItems[i].Background = current
                    ? new SolidColorBrush(_theme.TrackBackground)
                    : Brushes.Transparent;
            }

            SettingPage page = _pages[index];
            _content.Children.Clear();
            _content.Children.Add(BuildHeader(page));

            foreach (SettingGroup group in page.Groups)
                _content.Children.Add(BuildGroup(group));

            _footer.Text = "Changes apply immediately and are written to settings.ini.";
            _scroller.ScrollToTop();
        }

        private FrameworkElement BuildHeader(SettingPage page)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
            stack.Children.Add(new TextBlock
            {
                Text = page.Title,
                FontSize = 19,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(_theme.Foreground)
            });

            if (!string.IsNullOrEmpty(page.Summary))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = page.Summary,
                    FontSize = 12,
                    Margin = new Thickness(0, 3, 0, 0),
                    Foreground = new SolidColorBrush(_theme.Muted),
                    TextWrapping = TextWrapping.Wrap
                });
            }
            return stack;
        }

        private FrameworkElement BuildGroup(SettingGroup group)
        {
            var rows = new StackPanel();

            if (!string.IsNullOrEmpty(group.Title))
            {
                rows.Children.Add(new TextBlock
                {
                    Text = group.Title.ToUpperInvariant(),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 0, 0, 10),
                    Foreground = new SolidColorBrush(_theme.Muted)
                });
            }

            foreach (SettingDescriptor setting in group.Settings)
            {
                FrameworkElement row = SettingRow.Create(setting, _theme, OnSettingChanged);
                if (row != null)
                    rows.Children.Add(row);
            }

            return new Border
            {
                Child = rows,
                Background = new SolidColorBrush(_theme.IsDark
                    ? Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)
                    : Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(_theme.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16, 14, 16, 2),
                Margin = new Thickness(0, 0, 0, 14)
            };
        }

        private void OnSettingChanged()
        {
            EventHandler handler = Changed;
            if (handler != null)
                handler(this, EventArgs.Empty);

            // A change can enable or disable a neighbour - gamma only matters on the gamma curve -
            // so the page is rebuilt rather than left showing a stale enabled state.
            Dispatcher.BeginInvoke(new Action(Refresh));
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape)
                return;
            Hide();
            e.Handled = true;
        }
    }
}
