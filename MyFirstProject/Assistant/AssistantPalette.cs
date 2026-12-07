using Autodesk.AutoCAD.Windows;
using System.Windows.Forms;

namespace MyFirstProject.Assistant;

internal static class AssistantPalette
{
    private const string Key = "Civil3DTools.Assistant.Control";
    private static AssistantControl? _control;
    private static PaletteSet? _palette;
    private static int _index;

    public static void Attach(PaletteSet palette)
    {
        if (_control != null && !_control.IsDisposed && ReferenceEquals(_palette, palette)) return;
        if (AppDomain.CurrentDomain.GetData(Key) is Control old)
        {
            for (int i = palette.Count - 1; i >= 0; i--)
                if (palette[i].Name == "Trợ lý AI") palette.Remove(i);
            old.Dispose();
        }
        _palette = palette;
        palette.MinimumSize = new System.Drawing.Size(Math.Max(320, palette.MinimumSize.Width), Math.Max(400, palette.MinimumSize.Height));
        _control = new AssistantControl(Configure) { Dock = DockStyle.Fill };
        _index = palette.Count;
        palette.Add("Trợ lý AI", _control);
        AppDomain.CurrentDomain.SetData(Key, _control);
    }

    public static void Focus()
    {
        if (_palette == null) return;
        _palette.Visible = true; _palette.Activate(_index);
        _control?.ReloadConfiguration();
    }

    public static void Stop()
    {
        _control?.Dispose(); _control = null;
    }

    private static void Configure()
    {
        using var form = new Commands.CT.CauHinhTroLyAI.CauHinhTroLyAIForm();
        if (Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(form) == DialogResult.OK)
            _control?.ReloadConfiguration();
    }
}
