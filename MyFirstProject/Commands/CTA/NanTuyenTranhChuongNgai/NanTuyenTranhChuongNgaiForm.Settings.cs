using System.Drawing;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.UI;
using Service = MyFirstProject.Commands.CTA.NanTuyenTranhChuongNgai.NanTuyenTranhChuongNgaiService;
using WinFormsComboBox = System.Windows.Forms.ComboBox;

namespace MyFirstProject.Commands.CTA.NanTuyenTranhChuongNgai;

internal partial class NanTuyenTranhChuongNgaiForm
{
    private static Size _lastFormSize;
    private static ObjectId _lastLayer = ObjectId.Null, _lastStyle = ObjectId.Null, _lastLabels = ObjectId.Null;
    private static RoadSource? _lastSource;
    private static Obstacle? _lastObstacle;
    private static string _lastName = "", _lastStandard = "", _lastFrom = "", _lastTo = "", _lastStep = "", _lastLimit = "";
    private static string _lastError = "0,01", _lastCap = "100";
    private static int _lastSide, _lastPiRow;
    private static int? _lastSpeed;
    private static string?[][] _lastPi = [], _lastWidths = [];

    private static string?[][] ReadTable(DataGridView grid, int start) => grid.Rows.Cast<DataGridViewRow>()
        .Select(row => row.Cells.Cast<DataGridViewCell>().Skip(start).Select(c => c.Value?.ToString()).ToArray()).ToArray();

    private static void RestoreTable(DataGridView grid, int start, string?[][] values)
    {
        if (grid.Rows.Count != values.Length) return;
        for (int i = 0; i < values.Length; i++)
            for (int j = 0; j < values[i].Length; j++)
                grid.Rows[i].Cells[start + j].Value = values[i][j];
    }

    private void SaveCurrentSettings()
    {
        _pi.EndEdit();
        _width.EndEdit();
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        _lastLayer = DrawingComboBoxes.GetSelectedId(_layer);
        _lastStyle = DrawingComboBoxes.GetSelectedId(_style);
        _lastLabels = DrawingComboBoxes.GetSelectedId(_labels);
        _lastSource = _source;
        _lastObstacle = _obstacle;
        _lastName = _name.Text;
        _lastStandard = _standard.Text;
        _lastSpeed = _speed.SelectedItem as int?;
        _lastFrom = _from.Text;
        _lastTo = _to.Text;
        _lastStep = _step.Text;
        _lastLimit = _limit.Text;
        _lastError = _error.Text;
        _lastCap = _cap.Text;
        _lastSide = _side.SelectedIndex;
        _lastPiRow = _pi.CurrentCell?.RowIndex ?? 0;
        _lastPi = ReadTable(_pi, 4);
        _lastWidths = ReadTable(_width, 1);
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize.IsEmpty ? Size : _lastFormSize);
        void SelectSaved(WinFormsComboBox combo, ObjectId id)
        {
            if (PersistentState.IsAlive(id, _db)) DrawingComboBoxes.SelectById(combo, id);
        }
        SelectSaved(_layer, _lastLayer);
        SelectSaved(_style, _lastStyle);
        SelectSaved(_labels, _lastLabels);
        _name.Text = _lastName;
        _standard.SelectedItem = _lastStandard;
        _speed.SelectedItem = _lastSpeed;
        _step.Text = _lastStep;
        _limit.Text = _lastLimit;
        _error.Text = _lastError;
        _cap.Text = _lastCap;
        _side.SelectedIndex = _lastSide;
        RestoreTable(_width, 1, _lastWidths);
        ResetPreview();
        try
        {
            if (_lastSource is { } source && PersistentState.IsAlive(source.Id, _db) &&
                source.SameAs(Service.ReadSource(_db, source.Id)))
            {
                LoadSource(source);
                _from.Text = _lastFrom;
                _to.Text = _lastTo;
                RestoreTable(_pi, 4, _lastPi);
                if (_lastPiRow < _pi.Rows.Count) _pi.CurrentCell = _pi.Rows[_lastPiRow].Cells[0];
            }
            if (_lastObstacle is not { } barrier || !PersistentState.IsAlive(barrier.First.Id, _db)) return;
            var a = Service.ReadBoundary(_db, barrier.First.Id, barrier.Second == null);
            if (!a.SameAs(barrier.First)) return;
            if (barrier.Second is not { } b) { LoadObstacle(barrier); return; }
            if (!PersistentState.IsAlive(b.Id, _db) || !b.SameAs(Service.ReadBoundary(_db, b.Id, false))) return;
            _boundary.Text = "Hai mép cũ · cần xác nhận lại hướng và cạnh khép";
            Shown += (_, _) => RunUi(() => ConfirmBanks(a, b));
        }
        catch (Exception ex) { _summary.Text = "Không khôi phục được lựa chọn: " + ex.Message; }
    }
}
