using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.Cad.Rebar2D;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.BoTriThep2D;

internal sealed partial class BoTriThep2DForm
{
    private static BoTriThep2DOptions? _last;
    private static ObjectId _lastSpace;
    private static Size _lastFormSize;
    private NumericUpDown[] Inputs() => [_width, _height, _length, _cover, _topCount, _topDia,
        _bottomCount, _bottomDia, _tieDia, _step, _tieExtra, _topExtra, _bottomExtra];

    private void SaveCurrentSettings()
    {
        _last = Read();
        _lastSpace = _db.CurrentSpaceId;
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        _fields.Restore(_last != null && _lastSpace == _db.CurrentSpaceId ? _last.Units : DraftUnits.For(_db));
        _name.Text = _last?.Name ?? "D1";
        if (_last == null) return;
        _auto.Checked = _last.AutoPlace;
        _members.Value = _last.Members;
        var s = _last.Spec;
        int[] values = [s.Width, s.Height, s.Length, s.Cover, s.TopCount, s.TopDia, s.BottomCount,
            s.BottomDia, s.TieDia, s.MaxStep, s.TieExtra, s.TopExtra, s.BottomExtra];
        var inputs = Inputs();
        for (int i = 0; i < inputs.Length; i++) PersistentState.SetValueSafe(inputs[i], values[i]);
    }
}
