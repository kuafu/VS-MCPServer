using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using CodingWithCalvin.MCPServer.Commands;
using CodingWithCalvin.MCPServer.Services;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CodingWithCalvin.MCPServer.ToolWindows;

/// <summary>
/// Content of <see cref="ServerStatusWindow"/>. Polls only while it is visible, so a closed or
/// hidden window costs nothing.
/// </summary>
internal sealed class ServerStatusControl : UserControl
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);

    private readonly DispatcherTimer _timer;
    private readonly Ellipse _dot = new Ellipse
    {
        Width = 10,
        Height = 10,
        Margin = new Thickness(0, 0, 8, 0),
        VerticalAlignment = VerticalAlignment.Center
    };

    private readonly TextBlock _headline = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 15 };
    private readonly TextBlock _hint = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(18, 4, 0, 0) };
    private readonly Grid _rows = new Grid { Margin = new Thickness(18, 6, 0, 0) };
    private readonly Button _start;
    private readonly Button _stop;
    private readonly Button _restart;
    private bool _isRefreshing;

    public ServerStatusControl()
    {
        SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
        SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
        SetResourceReference(FontFamilyProperty, VsFonts.EnvironmentFontFamilyKey);
        SetResourceReference(FontSizeProperty, VsFonts.EnvironmentFontSizeKey);

        _start = CreateButton("启动", ServerCommands.OnStartServer);
        _stop = CreateButton("停止", ServerCommands.OnStopServer);
        _restart = CreateButton("重启", ServerCommands.OnRestartServer);
        SetServerButtons(canStart: false, canStop: false);

        _rows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var title = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 24, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        title.Children.Add(_dot);
        title.Children.Add(_headline);

        // Announced by screen readers when the state changes.
        AutomationProperties.SetLiveSetting(_headline, AutomationLiveSetting.Polite);

        // A panel of their own, so that in a narrow window the buttons move to the next line together.
        var buttons = new WrapPanel();
        buttons.Children.Add(_start);
        buttons.Children.Add(_stop);
        buttons.Children.Add(_restart);
        buttons.Children.Add(CreateButton("复制地址", ServerCommands.OnCopyServerUrl));

        // State and buttons share the first line and stay put; only the details below scroll.
        // Docked at the bottom, where the window opens first, it is wide but not tall.
        var header = new WrapPanel { Margin = new Thickness(12, 8, 12, 0) };
        header.Children.Add(title);
        header.Children.Add(buttons);
        DockPanel.SetDock(header, Dock.Top);

        var details = new StackPanel { Margin = new Thickness(12, 0, 12, 8) };
        details.Children.Add(_hint);
        details.Children.Add(_rows);

        var content = new DockPanel();
        content.Children.Add(header);
        content.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = details
        });
        Content = content;

        _timer = new DispatcherTimer { Interval = RefreshInterval };
        _timer.Tick += (sender, e) => _ = RefreshAsync();
        IsVisibleChanged += OnIsVisibleChanged;
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            _timer.Start();
            _ = RefreshAsync();
        }
        else
        {
            _timer.Stop();
        }
    }

    private async Task RefreshAsync()
    {
        // A server that does not answer takes longer than one timer interval to time out.
        if (_isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        try
        {
            var status = await ServerStatusReader.ReadAsync();
            Show(ServerStatusText.Describe(status, DateTime.UtcNow));
            SetServerButtons(canStart: !status.IsProcessRunning, canStop: status.IsProcessRunning);
        }
        catch (Exception ex)
        {
            _headline.Text = "读取状态失败";
            ShowHint(ex.Message);
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void Show(ServerStatusView view)
    {
        _dot.Fill = DotBrush(view.Health);
        _headline.Text = view.Headline;
        ShowHint(view.Hint);

        for (var i = 0; i < view.Rows.Count; i++)
        {
            if (_rows.RowDefinitions.Count <= i)
            {
                AddRow(i);
            }

            ((TextBlock)_rows.Children[i * 2]).Text = view.Rows[i].Label;
            ((TextBlock)_rows.Children[(i * 2) + 1]).Text = view.Rows[i].Value;
        }
    }

    private void ShowHint(string? hint)
    {
        _hint.Text = hint ?? string.Empty;
        _hint.Visibility = hint == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AddRow(int index)
    {
        _rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var label = new TextBlock { Margin = new Thickness(0, 2, 16, 2) };
        label.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.SystemGrayTextBrushKey);
        var value = new TextBlock { Margin = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap };

        Grid.SetRow(label, index);
        Grid.SetRow(value, index);
        Grid.SetColumn(value, 1);
        _rows.Children.Add(label);
        _rows.Children.Add(value);
    }

    private void SetServerButtons(bool canStart, bool canStop)
    {
        _start.IsEnabled = canStart;
        _stop.IsEnabled = canStop;
        _restart.IsEnabled = canStop;
    }

    private static Button CreateButton(string text, RoutedEventHandler onClick)
    {
        var button = new Button
        {
            Content = text,
            MinWidth = 72,
            Padding = new Thickness(10, 3, 10, 3),
            Margin = new Thickness(0, 0, 8, 4)
        };
        button.SetResourceReference(StyleProperty, VsResourceKeys.ButtonStyleKey);
        button.Click += onClick;
        return button;
    }

    // Readable on both the light and the dark theme. The headline says the same in words.
    private static Brush DotBrush(ServerHealth health) => health switch
    {
        ServerHealth.Running => Brushes.MediumSeaGreen,
        ServerHealth.Starting => Brushes.Goldenrod,
        ServerHealth.NotResponding => Brushes.IndianRed,
        _ => Brushes.Gray
    };
}
