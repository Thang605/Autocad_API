using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using Database = Autodesk.AutoCAD.DatabaseServices.Database;
using DxfCode = Autodesk.AutoCAD.DatabaseServices.DxfCode;
using ObjectId = Autodesk.AutoCAD.DatabaseServices.ObjectId;
using TypedValue = Autodesk.AutoCAD.DatabaseServices.TypedValue;

namespace MyFirstProject.Commands.CTC.CorridorMangLuoi;

internal sealed partial class CorridorMangLuoiForm : Form
{
    private readonly Database _db;
    private readonly Editor _ed;
    private ObjectId[] _curbs = Array.Empty<ObjectId>();
    private ObjectId[] _edges = Array.Empty<ObjectId>();
    private CorridorMangLuoiOptions? _reviewed;
    private bool _selecting;
    internal CorridorMangLuoiOptions? Options { get; private set; }
    internal string PreviewReport { get; private set; } = "";

    internal CorridorMangLuoiForm(Database db, Editor ed, Catalog catalog)
    {
        _db = db;
        _ed = ed;
        BuildLayout();
        LoadDrawingData(catalog);
        RestoreLastSettings();
        UpdateCounts();
        ResetReview();
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (!_grid.IsCurrentCellDirty) return;
            ResetReview();
            if (_grid.CurrentCell is DataGridViewCheckBoxCell or DataGridViewComboBoxCell)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex < 0 || _selecting) return;
            ResetReview();
            if (e.ColumnIndex == 0) UpdateCounts();
        };
        foreach (var field in new[] { _name, _widthTarget, _elevationTarget, _edgeTarget })
            field.TextChanged += (_, _) => ResetReview();
        _turn.SelectedIndexChanged += (_, _) => ResetReview();
        _surface.SelectedIndexChanged += (_, _) => ResetReview();
        _radius.ValueChanged += (_, _) => ResetReview();
        _sidewalk.ValueChanged += (_, _) => ResetReview();
        FormClosing += (_, _) => SaveCurrentSettings();
    }

    private void LoadDrawingData(Catalog catalog)
    {
        _turn.Items.AddRange(catalog.Assemblies);
        _surface.Items.Add(new PickItem(ObjectId.Null, "Không dùng"));
        _surface.Items.AddRange(catalog.Surfaces);
        _surface.SelectedIndex = 0;
        var assemblies = catalog.Assemblies.Prepend(new PickItem(ObjectId.Null, "—")).ToArray();
        foreach (string key in new[] { "full", "left", "right" })
        {
            var column = (DataGridViewComboBoxColumn)_grid.Columns[key]!;
            column.DataSource = assemblies;
            column.DisplayMember = nameof(PickItem.Name);
            column.ValueMember = nameof(PickItem.Id);
        }
        foreach (var axis in catalog.Axes)
        {
            var row = _grid.Rows[_grid.Rows.Add()];
            row.Tag = axis.Line;
            var profile = (DataGridViewComboBoxCell)row.Cells["fg"];
            profile.DataSource = axis.Profiles.Prepend(new PickItem(ObjectId.Null,
                axis.Profiles.Length == 0 ? "Không có Profile" : "Chọn FG…")).ToArray();
            profile.DisplayMember = nameof(PickItem.Name);
            profile.ValueMember = nameof(PickItem.Id);
            var grade = axis.Profiles.Length == 1 ? axis.Profiles[0].Id : ObjectId.Null;
            row.SetValues(false, axis.Line.Name, grade, ObjectId.Null, ObjectId.Null, ObjectId.Null, "", "", "");
        }
    }

    private IEnumerable<DataGridViewRow> CheckedRows() =>
        _grid.Rows.Cast<DataGridViewRow>().Where(row => row.Cells["use"].Value is true);

    private void UpdateCounts()
    {
        _count.Text = $"{CheckedRows().Count()}/{_grid.RowCount} tuyến";
        _curbCount.Text = $"{_curbs.Length} đối tượng";
        _edgeCount.Text = $"{_edges.Length} đối tượng";
    }

    private void SelectRoutes(bool selected)
    {
        if (!_grid.EndEdit()) return;
        _selecting = true;
        try
        {
            foreach (DataGridViewRow row in _grid.Rows) row.Cells["use"].Value = selected;
        }
        finally
        {
            _selecting = false;
            UpdateCounts();
            ResetReview();
        }
    }

    private void CopyRoute()
    {
        if (!_grid.EndEdit() || _grid.CurrentRow is not { } source) return;
        var targets = CheckedRows().Where(row => row != source).ToArray();
        if (targets.Length == 0)
        {
            Warn("Đánh dấu các tuyến đích, sau đó đặt con trỏ vào dòng nguồn.");
            return;
        }
        if (!Confirm($"Ghi đè Assembly, bề rộng và dốc của {targets.Length} tuyến theo {source.Cells["line"].Value}?\nĐường đỏ từng tuyến vẫn giữ nguyên.")) return;
        foreach (var row in targets)
            foreach (string key in new[] { "full", "left", "right", "wl", "wr", "slope" })
                row.Cells[key].Value = source.Cells[key].Value;
    }

    private void PickGeometry(bool curb)
    {
        try
        {
            var prompt = new PromptSelectionOptions
            {
                MessageForAdding = curb ? "\nChọn bó vỉa (ARC hoặc LWPOLYLINE): " : "\nChọn mép ngoài hè (LWPOLYLINE): "
            };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, curb ? "ARC,LWPOLYLINE" : "LWPOLYLINE") });
            PromptSelectionResult result;
            using (_ed.StartUserInteraction(this)) result = _ed.GetSelection(prompt, filter);
            if (result.Status != PromptStatus.OK) return;
            var ids = PersistentState.FilterAlive(result.Value.GetObjectIds(), _db);
            if (ids.Count > 0) SetGeometry(curb, ids.ToArray());
        }
        catch (System.Exception ex) { Warn(ex.Message); }
    }

    private void SetGeometry(bool curb, ObjectId[] ids)
    {
        if (curb) _curbs = ids;
        else _edges = ids;
        UpdateCounts();
        ResetReview();
    }

    private ObjectId CheckId(ObjectId id, string label, bool optional = false)
    {
        if (optional && id.IsNull) return id;
        if (!PersistentState.IsAlive(id, _db)) throw new InvalidOperationException($"{label}: chưa chọn hoặc không còn hợp lệ.");
        return id;
    }

    private RouteOption ReadRoute(DataGridViewRow row)
    {
        var line = (PickItem)row.Tag!;
        double Number(string key, bool width)
        {
            string text = CellText(row, key).Trim().Replace(',', '.');
            if (!double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value) || (width && value <= 0))
                throw new InvalidOperationException($"{line.Name}: nhập {(_grid.Columns[key]!.HeaderText)} " +
                    (width ? "lớn hơn 0." : "có dấu theo thiết kế, ví dụ -2."));
            return value;
        }
        ObjectId Id(string key, bool optional = false) =>
            CheckId(CellId(row, key), $"{line.Name} • {_grid.Columns[key]!.HeaderText}", optional);
        return new RouteOption(CheckId(line.Id, line.Name), Id("fg"), Id("full"), Id("left", true), Id("right", true),
            Number("wl", true), Number("wr", true), Number("slope", false));
    }

    private CorridorMangLuoiOptions ReadOptions()
    {
        if (!_grid.EndEdit()) throw new InvalidOperationException("Kiểm tra lại ô vừa nhập.");
        var rows = CheckedRows().ToArray();
        if (rows.Length < 2) throw new InvalidOperationException("Chọn ít nhất hai tim tuyến.");
        if (string.IsNullOrWhiteSpace(_name.Text)) throw new InvalidOperationException("Nhập tên Corridor.");
        foreach (var id in _curbs) CheckId(id, "Bó vỉa");
        foreach (var id in _edges) CheckId(id, "Mép ngoài hè");
        if (_curbs.Intersect(_edges).Any()) throw new InvalidOperationException("Không dùng cùng một đường làm bó vỉa và mép ngoài hè.");
        return new CorridorMangLuoiOptions(_name.Text.Trim(), rows.Select(ReadRoute).ToArray(),
            CheckId(SelectedId(_turn), "Assembly rẽ"), CheckId(SelectedId(_surface), "Mặt EG", true),
            (double)_radius.Value, (double)_sidewalk.Value, _widthTarget.Text.Trim(),
            _elevationTarget.Text.Trim(), _edgeTarget.Text.Trim(), _curbs, _edges);
    }

    private void ResetReview()
    {
        _reviewed = null;
        PreviewReport = "";
        _create.Enabled = false;
        _report.Text = "Nhấn Xem trước để kiểm tra phương án hiện tại trước khi tạo Corridor.";
    }

    // Các mảng trong record cần so sánh theo nội dung, không theo tham chiếu.
    private static bool Matches(CorridorMangLuoiOptions current, CorridorMangLuoiOptions previous) =>
        current.Routes.SequenceEqual(previous.Routes) && current.Curbs.SequenceEqual(previous.Curbs) &&
        current.Edges.SequenceEqual(previous.Edges) &&
        (current with { Routes = previous.Routes, Curbs = previous.Curbs, Edges = previous.Edges }) == previous;

    private void Review(bool create)
    {
        try
        {
            var current = ReadOptions();
            if (!create)
            {
                ResetReview();
                using var wait = FormBuilder.WaitCursor(this);
                string report = CorridorMangLuoiService.Preview(_db, current);
                if (string.IsNullOrWhiteSpace(report)) throw new InvalidOperationException("Không có kết quả xem trước.");
                _reviewed = current;
                PreviewReport = report;
                _report.Text = report.ReplaceLineEndings();
                _tabs.SelectedIndex = 1;
                _create.Enabled = true;
                return;
            }
            if (_reviewed == null || !Matches(current, _reviewed) || string.IsNullOrWhiteSpace(PreviewReport))
                throw new InvalidOperationException("Thông số đã thay đổi. Vui lòng xem trước lại.");
            _tabs.SelectedIndex = 1;
            if (!Confirm($"Tạo Corridor “{current.Name}” cho {current.Routes.Length} tuyến trong bản vẽ hiện tại theo báo cáo vừa xem?")) return;
            Options = _reviewed;
            DialogResult = DialogResult.OK;
        }
        catch (System.Exception ex)
        {
            ResetReview();
            _tabs.SelectedIndex = 0;
            Warn(ex.Message);
        }
    }

    private bool Confirm(string text) => MessageBox.Show(this, text, Text, MessageBoxButtons.YesNo,
        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void Warn(string text) => MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
