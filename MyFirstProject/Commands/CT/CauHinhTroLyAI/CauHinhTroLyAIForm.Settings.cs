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
            Provider = _provider.SelectedIndex switch { 1 => "anthropic", AntigravityIndex => "antigravity", _ => "" },
            Endpoint = _endpoint.Text.Trim(), Model = _model.Text.Trim(),
            ReasoningEffort = _reasoning.SelectedItem?.ToString() ?? "auto",
            ProviderTimeoutSeconds = (int)_timeout.Value,
            ApiKeyEnvironmentVariable = _keyVariable.Text.Trim(), HostPath = _host.Text.Trim(),
            MaxSteps = (int)_steps.Value,
            Voice = new VoiceSettings { Enabled = _voiceEnabled.Checked, SpeakReplies = _speakReplies.Checked,
                InstallRoot = _voiceRoot.Text.Trim(), MaxRecordingSeconds = (int)_recordingLimit.Value },
            LibraryRoots = _roots.Lines.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToArray()
        }
    };

    private void RestoreLastSettings()
    {
        var saved = AssistantSettings.Load();
        _last ??= new() { Settings = saved };
        // A quick selection in the palette must not be overwritten by this form's cache.
        _last.Settings.ReasoningEffort = saved.ReasoningEffort;
        AssistantSettings settings = _last.Settings;
        _provider.SelectedIndex = settings.Provider switch { "anthropic" => 1, "antigravity" => AntigravityIndex, _ => 0 };
        _endpoint.Text = settings.Endpoint; _model.Text = settings.Model;
        _reasoning.SelectedItem = settings.ReasoningEffort.Length == 0 ? "auto" : settings.ReasoningEffort;
        PersistentState.SetValueSafe(_timeout, settings.ProviderTimeoutSeconds);
        _keyVariable.Text = settings.ApiKeyEnvironmentVariable; _host.Text = settings.HostPath;
        _voiceEnabled.Checked = settings.Voice.Enabled; _speakReplies.Checked = settings.Voice.SpeakReplies;
        _voiceRoot.Text = settings.Voice.InstallRoot;
        PersistentState.SetValueSafe(_recordingLimit, settings.Voice.MaxRecordingSeconds);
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
