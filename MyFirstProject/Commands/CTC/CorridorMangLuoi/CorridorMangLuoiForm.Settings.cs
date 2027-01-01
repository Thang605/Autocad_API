using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using ObjectId = Autodesk.AutoCAD.DatabaseServices.ObjectId;
using WinFormsComboBox = System.Windows.Forms.ComboBox;

namespace MyFirstProject.Commands.CTC.CorridorMangLuoi;

internal sealed partial class CorridorMangLuoiForm
{
    // Giữ cả dòng chưa đánh dấu và ô nhập dở khi đóng bằng Hủy.
    private sealed record SavedRow(bool Use, ObjectId Grade, ObjectId Full, ObjectId Left, ObjectId Right,
        string WidthLeft, string WidthRight, string Slope);
    private sealed record SavedForm(string Name, ObjectId Turn, ObjectId Surface, decimal Radius, decimal Sidewalk,
        string Width, string Elevation, string Edge, ObjectId[] Curbs, ObjectId[] Edges, Dictionary<ObjectId, SavedRow> Rows);
    private static SavedForm? _last;
    private static Size _lastFormSize = new(1160, 795);

    private static ObjectId SelectedId(WinFormsComboBox box) => (box.SelectedItem as PickItem)?.Id ?? ObjectId.Null;
    private static ObjectId CellId(DataGridViewRow row, string key) => row.Cells[key].Value is ObjectId id ? id : ObjectId.Null;
    private static string CellText(DataGridViewRow row, string key) => row.Cells[key].Value?.ToString() ?? "";

    private void SaveCurrentSettings()
    {
        _grid.EndEdit();
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        var rows = new Dictionary<ObjectId, SavedRow>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            var line = (PickItem)row.Tag!;
            rows[line.Id] = new SavedRow(row.Cells["use"].Value is true, CellId(row, "fg"), CellId(row, "full"),
                CellId(row, "left"), CellId(row, "right"), CellText(row, "wl"), CellText(row, "wr"), CellText(row, "slope"));
        }
        _last = new SavedForm(_name.Text, SelectedId(_turn), SelectedId(_surface), _radius.Value, _sidewalk.Value,
            _widthTarget.Text, _elevationTarget.Text, _edgeTarget.Text, _curbs, _edges, rows);
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        if (_last is not { } last) return;
        _name.Text = last.Name;
        _widthTarget.Text = last.Width;
        _elevationTarget.Text = last.Elevation;
        _edgeTarget.Text = last.Edge;
        PersistentState.SetValueSafe(_radius, last.Radius);
        PersistentState.SetValueSafe(_sidewalk, last.Sidewalk);
        _curbs = PersistentState.FilterAlive(last.Curbs, _db).ToArray();
        _edges = PersistentState.FilterAlive(last.Edges, _db).ToArray();
        RestoreChoice(_turn, last.Turn);
        RestoreChoice(_surface, last.Surface);
        foreach (DataGridViewRow row in _grid.Rows)
        {
            var line = (PickItem)row.Tag!;
            if (!last.Rows.TryGetValue(line.Id, out var saved) || !PersistentState.IsAlive(line.Id, _db)) continue;
            row.Cells["use"].Value = saved.Use;
            row.Cells["wl"].Value = saved.WidthLeft;
            row.Cells["wr"].Value = saved.WidthRight;
            row.Cells["slope"].Value = saved.Slope;
            row.Cells["fg"].Value = ObjectId.Null;
            RestoreCell(row, "fg", saved.Grade);
            RestoreCell(row, "full", saved.Full);
            RestoreCell(row, "left", saved.Left);
            RestoreCell(row, "right", saved.Right);
        }
    }

    private void RestoreChoice(WinFormsComboBox box, ObjectId id)
    {
        if (!PersistentState.IsAlive(id, _db)) return;
        var match = box.Items.OfType<PickItem>().FirstOrDefault(item => item.Id == id);
        if (match != null) box.SelectedItem = match;
    }

    private void RestoreCell(DataGridViewRow row, string key, ObjectId id)
    {
        var cell = (DataGridViewComboBoxCell)row.Cells[key];
        if (PersistentState.IsAlive(id, _db) && cell.DataSource is PickItem[] choices && choices.Any(item => item.Id == id))
            cell.Value = id;
    }
}
