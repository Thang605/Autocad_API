using System.Drawing;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using WinFormsComboBox = System.Windows.Forms.ComboBox;

namespace MyFirstProject.Commands.CTA.ThietKeTimTuyen;

public partial class ThietKeTimTuyenForm
{
    private sealed record InputRow(string? X, string? Y, string? Mode, string? Tolerance, string? Radius, string? Ls);
    private static Size _lastFormSize = Size.Empty;
    private static ObjectId _lastSourceId = ObjectId.Null;
    private static ObjectId _lastLayer = ObjectId.Null, _lastStyle = ObjectId.Null, _lastLabels = ObjectId.Null;
    private static string _lastName = "", _lastStandard = "";
    private static int? _lastSpeed;
    private static RoadVertex[] _lastSource = [];
    private static InputRow[] _lastRows = [];
    private static int _lastRowIndex;

    private void SaveCurrentSettings()
    {
        _grid.EndEdit();
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        _lastName = _name.Text;
        _lastStandard = _standard.Text;
        _lastSpeed = _speed.SelectedItem as int?;
        _lastLayer = Selected(_layer);
        _lastStyle = Selected(_style);
        _lastLabels = Selected(_labels);
        _lastSourceId = _sourceId;
        _lastSource = _source;
        _lastRowIndex = _grid.CurrentCell?.RowIndex ?? 0;
        _lastRows = _grid.Rows.Cast<DataGridViewRow>().Select(row =>
        {
            string? Get(string key) => row.Cells[key].Value?.ToString();
            return new InputRow(Get("X"), Get("Y"), Get("Lock"), Get("Tol"), Get("R"), Get("Ls"));
        }).ToArray();
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize.IsEmpty ? Size : _lastFormSize);
        _name.Text = _lastName;
        _standard.SelectedItem = _lastStandard;
        if (_lastSpeed.HasValue) _speed.SelectedItem = _lastSpeed.Value;
        void Restore(WinFormsComboBox combo, ObjectId id)
        {
            if (PersistentState.IsAlive(id, _db)) DrawingComboBoxes.SelectById(combo, id);
        }
        Restore(_layer, _lastLayer);
        Restore(_style, _lastStyle);
        Restore(_labels, _lastLabels);
        InvalidateResult();
        if (!PersistentState.IsAlive(_lastSourceId, _db)) return;
        try
        {
            var (vertices, caption) = ThietKeTimTuyenService.ReadSource(_db, _lastSourceId);
            if (!vertices.SequenceEqual(_lastSource) || vertices.Length != _lastRows.Length)
            {
                _result.Text = "Nguồn đã thay đổi. Không áp dụng bảng PI cũ; hãy chọn lại nguồn.";
                return;
            }
            LoadSource(_lastSourceId, vertices, caption, _lastRows);
            if (_lastRowIndex >= 0 && _lastRowIndex < vertices.Length)
                _grid.CurrentCell = _grid.Rows[_lastRowIndex].Cells["PI"];
        }
        catch (Exception ex)
        {
            _result.Text = "Không thể khôi phục nguồn: " + ex.Message;
        }
    }
}
