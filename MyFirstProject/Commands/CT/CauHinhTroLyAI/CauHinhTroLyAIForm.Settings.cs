using System.Drawing;
using Civil3D.Assistant;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CT.CauHinhTroLyAI;
public partial class CauHinhTroLyAIForm
{
    private static CauHinhTroLyAIOptions? _last;
    private static Size _lastFormSize = Size.Empty;

    private CauHinhTroLyAIOptions ReadOptionsFromControls() => new()
    {
        Settings = new AssistantSettings
        {
            Endpoint = _endpoint.Text.Trim(), Model = _model.Text.Trim(),
            ApiKeyEnvironmentVariable = _keyVariable.Text.Trim(), HostPath = _host.Text.Trim(),
            MaxSteps = (int)_steps.Value,
            LibraryRoots = _roots.Lines.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToArray()
        }
    };

    private void RestoreLastSettings()
    {
        _last ??= new() { Settings = AssistantSettings.Load() };
        AssistantSettings settings = _last.Settings;
        _endpoint.Text = settings.Endpoint; _model.Text = settings.Model;
        _keyVariable.Text = settings.ApiKeyEnvironmentVariable; _host.Text = settings.HostPath;
        _roots.Lines = settings.LibraryRoots;
        PersistentState.SetValueSafe(_steps, settings.MaxSteps);
        PersistentState.RestoreFormSize(this, _lastFormSize);
    }

    private void SaveCurrentSettings()
    {
        _last = ReadOptionsFromControls();
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }
}
