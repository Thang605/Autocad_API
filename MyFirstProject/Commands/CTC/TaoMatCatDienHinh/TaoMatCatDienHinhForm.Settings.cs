using System.Drawing;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTC.TaoMatCatDienHinh;

public partial class TaoMatCatDienHinhForm
{
    // Lưu cả các ô nhập dở khi Hủy, tuyệt đối không ghi nhớ quyền nạp.
    private sealed record Settings(string Name, ObjectId Drawing, Point3d? Location, ObjectId Style, ObjectId Codes,
        string[] Paths, string[] Left, string[] Right);
    private static Settings? _last;
    private static Size _lastFormSize;

    private void SaveCurrentSettings()
    {
        _last = new(_name.Text, _db.BlockTableId, _location, DrawingComboBoxes.GetSelectedId(_style),
            DrawingComboBoxes.GetSelectedId(_codes), _paths.Select(x => x.Text).ToArray(),
            _left.Select(x => x.Text).ToArray(), _right.Select(x => x.Text).ToArray());
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        _trust.Checked = false;
        _style.SelectedIndex = _codes.SelectedIndex = -1;
        if (_last is not { } s) return;
        _name.Text = s.Name;
        for (int i = 0; i < _paths.Length; ++i) _paths[i].Text = s.Paths[i];
        for (int i = 0; i < Titles.Length; ++i)
        {
            _left[i].Text = s.Left[i];
            _right[i].Text = s.Right[i];
        }
        if (s.Drawing != _db.BlockTableId || !PersistentState.IsAlive(s.Drawing, _db)) return;
        if (PersistentState.IsAlive(s.Style, _db)) DrawingComboBoxes.SelectById(_style, s.Style);
        if (PersistentState.IsAlive(s.Codes, _db)) DrawingComboBoxes.SelectById(_codes, s.Codes);
        _location = s.Location;
        _point.Text = _location?.ToString() ?? "Chưa chọn";
    }
}
