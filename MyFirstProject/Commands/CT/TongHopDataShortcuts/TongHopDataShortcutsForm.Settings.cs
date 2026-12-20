using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CT.TongHopDataShortcuts;

internal sealed partial class TongHopDataShortcutsForm
{
    private static TongHopDataShortcutsOptions? _last;
    private static Size _lastFormSize;
    private ShortcutKey[] _remembered = [];

    private string[] Sources => _sources.Items.Cast<string>().ToArray();
    private ShortcutKey[] Selection => _objects.CheckedItems.Cast<ShortcutKey>().ToArray();

    private TongHopDataShortcutsOptions ReadOptions() => new(_working.Text.Trim(), _project.Text.Trim(),
        _mode.SelectedIndex == 1, Sources, _template.Text.Trim(), _output.Text.Trim(),
        _catalog == null ? _remembered : Selection);

    private void SaveCurrentSettings()
    {
        _last = ReadOptions();
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        if (_last == null) return;
        _working.Text = _last.Working;
        _project.Text = _last.Project;
        _mode.SelectedIndex = _last.Create ? 1 : 0;
        _template.Text = _last.Template;
        _output.Text = _last.Output;
        _sources.Items.AddRange(_last.Sources);
        // Không lưu ObjectId, kế hoạch hay quyền ghi. Chỉ đánh dấu lại khóa còn đúng sau khi đọc DWG.
        _remembered = _last.Selection;
    }
}
