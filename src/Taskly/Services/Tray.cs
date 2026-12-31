using System.Drawing;
using System.Windows;
using System.Windows.Forms;

namespace Taskly.Services;

internal sealed class Tray : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly Icon _image;
    private readonly ContextMenuStrip _menu = new();

    internal ToolStripItem OpenItem => _menu.Items[0];
    internal ToolStripItem ExitItem => _menu.Items[1];

    internal Tray(Action open, Action exit)
    {
        using var resource = System.Windows.Application.GetResourceStream(
            new Uri("/Taskly;component/Assets/Taskly.ico", UriKind.Relative)).Stream;
        _image = new Icon(resource, 16, 16);
        _menu.Items.Add("Open Taskly", null, (_, _) => open());
        _menu.Items.Add("Exit", null, (_, _) => exit());
        _icon = new NotifyIcon { Icon = _image, Text = "Taskly", ContextMenuStrip = _menu, Visible = true };
        _icon.DoubleClick += (_, _) => open();
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _image.Dispose();
    }
}
