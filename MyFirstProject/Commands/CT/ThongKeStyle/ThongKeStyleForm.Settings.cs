using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CT.ThongKeStyle;

internal sealed partial class ThongKeStyleForm
{
    private static ThongKeStyleOptions _last = new();
    private static Size _lastFormSize = new(1160, 710);

    private void SaveCurrentSettings()
    {
        // Chỉ lưu bộ lọc, không tự tích lại các mục xóa của lần trước.
        _last = Options;
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        _group.SelectedIndex = Math.Max(0, _group.Items.Cast<GroupItem>().ToList().FindIndex(x => x.Name == _last.Group));
        _search.Text = _last.Search;
        _only.Checked = _last.OnlySelectable;
    }
}
