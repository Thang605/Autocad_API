using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.Cad.Rebar2D;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.ThongKeThep;

internal sealed partial class ThongKeThepForm
{
    private static ThongKeThepOptions? _last;
    private static ObjectId _lastSpace;
    private static Size _lastFormSize;

    private void SaveCurrentSettings()
    {
        _last = new(_sources, _fields.Read(), _byDia.Checked, default);
        _lastSpace = _db.CurrentSpaceId;
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        bool same = _lastSpace == _db.CurrentSpaceId;
        _fields.Restore(same && _last != null ? _last.Units : DraftUnits.For(_db));
        if (_last == null) return;
        _byDia.Checked = _last.ByDiameter;
        if (!same) return;
        var live = PersistentState.FilterAlive(_last.Sources, _db);
        if (live.Count == _last.Sources.Length) _sources = live.ToArray();
    }
}
