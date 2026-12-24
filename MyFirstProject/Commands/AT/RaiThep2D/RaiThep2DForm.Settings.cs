using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.Cad.Rebar2D;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.RaiThep2D;

internal sealed partial class RaiThep2DForm
{
    private static RaiThep2DOptions? _last;
    private static ObjectId _lastSpace;
    private static Size _lastFormSize;

    private void SaveCurrentSettings()
    {
        _last = Read();
        _lastSpace = _db.CurrentSpaceId;
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        bool same = _lastSpace == _db.CurrentSpaceId;
        _fields.Restore(same && _last != null ? _last.Units : DraftUnits.For(_db));
        _mode.SelectedIndex = _last?.ByStep == false ? 1 : 0;
        _name.Text = _last?.Name ?? "S1";
        _mark.Text = _last?.Mark ?? "01";
        if (_last == null) return;
        if (same && PersistentState.IsAlive(_last.Source, _db)) _source = _last.Source;
        _members.Value = _last.Members;
        _dia.Value = _last.Diameter;
        _count.Value = _last.Count;
        _step.Value = _last.Step;
        _extra.Value = _last.Extra;
    }
}
