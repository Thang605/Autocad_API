using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTC.KiemTraAssembly;

internal sealed partial class KiemTraAssemblyForm
{
    private static ObjectId _lastAssemblyId = ObjectId.Null;
    private static int _lastMode;
    private static decimal _lastTolerance = .000001m;
    private static bool _lastProblems;
    private static readonly string?[,] LastSpecs = new string?[2, 6];
    private static Size _lastFormSize = Size.Empty;

    private void SaveCurrentSettings()
    {
        _specs.EndEdit();
        _lastAssemblyId = DrawingComboBoxes.GetSelectedId(_source);
        _lastMode = _mode.SelectedIndex;
        _lastTolerance = _tolerance.Value;
        _lastProblems = _problems.Checked;
        for (int r = 0; r < 2; r++)
            for (int c = 1; c <= 6; c++) LastSpecs[r, c - 1] = _specs[c, r].Value?.ToString();
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        if (PersistentState.IsAlive(_lastAssemblyId, _db)) DrawingComboBoxes.SelectById(_source, _lastAssemblyId);
        else if (!_lastAssemblyId.IsNull) _source.SelectedIndex = -1;
        _mode.SelectedIndex = _lastMode;
        _criteria.Visible = _lastMode == 1;
        PersistentState.SetValueSafe(_tolerance, _lastTolerance);
        _problems.Checked = _lastProblems;
        for (int r = 0; r < 2; r++)
            for (int c = 1; c <= 6; c++) _specs[c, r].Value = LastSpecs[r, c - 1];
    }
}
