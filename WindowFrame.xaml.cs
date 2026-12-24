using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace BlatmetroBrowser;

public partial class WindowFrame : UserControl
{
    private Window? _host;

    public WindowFrame()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            _host = Window.GetWindow(this);
            _host.StateChanged += Refresh;
            Refresh(this, EventArgs.Empty);
        };
        Unloaded += (_, _) =>
        {
            if (_host != null) _host.StateChanged -= Refresh;
            _host = null;
        };
    }

    private void Refresh(object? sender, EventArgs args)
    {
        var maximized = _host?.WindowState == WindowState.Maximized;
        var label = maximized ? "Восстановить" : "Развернуть";
        Maximize.ToolTip = label;
        AutomationProperties.SetName(Maximize, label);
        SizeIcon.Data = Geometry.Parse(maximized
            ? "M1,5 H11 V15 H1 Z M5,4 V1 H15 V11 H12"
            : "M1,1 H14 V14 H1 Z");
    }

    private void Minimize_Click(object sender, RoutedEventArgs args) => SystemCommands.MinimizeWindow(Window.GetWindow(this));
    private void Close_Click(object sender, RoutedEventArgs args) => SystemCommands.CloseWindow(Window.GetWindow(this));

    private void Maximize_Click(object sender, RoutedEventArgs args)
    {
        var host = Window.GetWindow(this);
        host.WindowState = host.WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }
}
