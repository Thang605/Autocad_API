using System.Drawing;
using System.Linq;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.TongDaiLuong;

public sealed partial class TongDaiLuongForm
{
    private static readonly CadSelectionState[] States = TongDaiLuongPreset.All.Select(_ => new CadSelectionState()).ToArray();
    private static int _lastPreset;
    private static Size _lastFormSize;

    /// <summary>Restores the consolidated window size independently of per-mode selections.</summary>
    private void RestoreLastSettings() => PersistentState.RestoreFormSize(this, _lastFormSize);

    /// <summary>Remembers the mode and window while the base form saves its active selection.</summary>
    private void SaveCurrentSettings()
    {
        _lastPreset = _preset.SelectedIndex;
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }
}