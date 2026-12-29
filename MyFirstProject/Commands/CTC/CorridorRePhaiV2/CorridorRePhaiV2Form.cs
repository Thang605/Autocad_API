using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTC.CorridorRePhaiV2;

internal sealed partial class CorridorRePhaiV2Form : Form
{
    private readonly Database _db;
    private readonly Editor _ed;
    private ObjectId[] _curbs = [], _edges = [];
    private CorridorRePhaiV2Options? _previewOptions;
    private PreviewRow[] _rows = [];
    private int _validCount;

    public CorridorRePhaiV2Options Options { get; private set; } = null!;
    public string[] SelectedKeys { get; private set; } = [];

    public CorridorRePhaiV2Form(Database db, Editor ed)
    {
        _db = db;
        _ed = ed;
        _settings = LastByDrawing.GetValue(db, static _ => new DrawingSettings());
        BuildLayout();
        try
        {
            using var wait = FormBuilder.WaitCursor(this);
            RestoreLastSettings(CorridorRePhaiV2Service.LoadCatalog(db));
            BindEvents();
            FormClosing += (_, _) => SaveCurrentSettings();
        }
        catch
        {
            // CommandGuard báo lỗi nạp dữ liệu; không ghi đè trạng thái bằng form chưa nạp xong.
            Dispose();
            throw;
        }
    }

    private void BindEvents()
    {
        _pickCurbs.Click += (_, _) => PickObjects(isCurb: true);
        _pickEdges.Click += (_, _) => PickObjects(isCurb: false);
        _clearCurbs.Click += (_, _) => SetSelection(true, []);
        _clearEdges.Click += (_, _) => SetSelection(false, []);
        _corridor.SelectedIndexChanged += InputChanged;
        _assembly.SelectedIndexChanged += InputChanged;
        _surface.SelectedIndexChanged += InputChanged;
        _profiles.ItemCheck += (_, _) => InvalidatePreview();
        _update.CheckedChanged += InputChanged;
        foreach (var number in new[] { _maxOffset, _maxSidewalk, _crossSlope })
        {
            number.TextChanged += InputChanged;
            number.ValueChanged += InputChanged;
        }
        _widthTarget.TextChanged += InputChanged;
        _elevationTarget.TextChanged += InputChanged;
        _edgeTarget.TextChanged += InputChanged;
        _results.ItemCheck += OnResultCheck;
        _preview.Click += (_, _) => ShowPreview();
        _execute.Click += (_, _) => Confirm();
    }

    private void PickObjects(bool isCurb)
    {
        try
        {
            var filter = new SelectionFilter([new TypedValue((int)DxfCode.Start, isCurb ? "ARC,LWPOLYLINE" : "LWPOLYLINE")]);
            var prompt = new PromptSelectionOptions
            {
                MessageForAdding = isCurb ? "\nChọn bó vỉa (ARC hoặc LWPOLYLINE chứa cung): "
                                         : "\nChọn mép ngoài hè (LWPOLYLINE): "
            };
            PromptSelectionResult picked;
            using (_ed.StartUserInteraction(this))
                picked = _ed.GetSelection(prompt, filter);
            if (picked.Status != PromptStatus.OK) return;

            var ids = PersistentState.FilterAlive(picked.Value.GetObjectIds(), _db);
            var other = new HashSet<ObjectId>(isCurb ? _edges : _curbs);
            var accepted = new List<ObjectId>();
            using (var tr = _db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (var id in ids)
                {
                    if (other.Contains(id)) continue;
                    var obj = tr.GetObject(id, OpenMode.ForRead);
                    if (isCurb ? obj is Arc || obj is Polyline pl && HasArc(pl) : obj is Polyline)
                        accepted.Add(id);
                }
                tr.Commit();
            }

            if (accepted.Count > 0) SetSelection(isCurb, accepted.ToArray());
            if (accepted.Count == 0 || accepted.Count < ids.Count)
            {
                string report = accepted.Count == 0 ? "Không thay đổi lựa chọn cũ."
                    : $"Đã nhận {accepted.Count}, bỏ qua {ids.Count - accepted.Count} đối tượng.";
                string rule = isCurb ? "Bó vỉa phải là ARC hoặc LWPOLYLINE có đoạn cung."
                                     : "Mép ngoài hè phải là LWPOLYLINE.";
                Warn($"{report}\n{rule} Không dùng chung đối tượng giữa hai nhóm.");
            }
        }
        catch (Exception ex)
        {
            Warn($"Không chọn được đối tượng trên bản vẽ.\n{ex.Message}");
        }
    }

    private static bool HasArc(Polyline polyline)
    {
        int segments = polyline.NumberOfVertices - (polyline.Closed ? 0 : 1);
        for (int i = 0; i < segments; i++)
            if (polyline.GetSegmentType(i) == SegmentType.Arc) return true;
        return false;
    }

    private void SetSelection(bool isCurb, ObjectId[] ids)
    {
        if (isCurb) _curbs = ids;
        else _edges = ids;
        RefreshSelection();
        InvalidatePreview();
    }

    private void RefreshSelection()
    {
        _curbSummary.Text = _curbs.Length == 0 ? "Chưa chọn" : $"{_curbs.Length} đối tượng";
        _edgeSummary.Text = _edges.Length == 0 ? "Chưa chọn" : $"{_edges.Length} đối tượng";
        _clearCurbs.Enabled = _curbs.Length > 0;
        _clearEdges.Enabled = _edges.Length > 0;
    }

    private void InputChanged(object? sender, EventArgs e) => InvalidatePreview();

    private void InvalidatePreview()
    {
        _previewOptions = null;
        _execute.Enabled = false;
        _results.Items.Clear();
        _rows = [];
        _summary.Text = "Nhấn Xem trước, sau đó tích các góc rẽ cần thực hiện.";
    }

    private bool ValidateInput(CorridorRePhaiV2Options options)
    {
        if (!PersistentState.IsAlive(options.CorridorId, _db))
            return Warn("Chọn Corridor trong bản vẽ hiện tại.", _corridor);
        if (!PersistentState.IsAlive(options.AssemblyId, _db))
            return Warn("Chọn Assembly cho góc rẽ.", _assembly);
        if (!options.SurfaceId.IsNull && !PersistentState.IsAlive(options.SurfaceId, _db))
            return Warn("Chọn lại Surface hoặc chọn Không dùng.", _surface);
        if (options.WidthTarget.Length == 0)
            return Warn("Nhập LogicalName cho bề rộng theo hai tim.", _widthTarget);
        if (options.ElevationTarget.Length == 0)
            return Warn("Nhập LogicalName cho đường dẫn cao độ 3D.", _elevationTarget);
        if (options.Curbs.Length == 0 || options.Curbs.Any(id => !PersistentState.IsAlive(id, _db)))
            return Warn("Chọn các cung bó vỉa trên bản vẽ.", _pickCurbs);
        if (options.EdgeTarget.Length > 0 && options.Edges.Length == 0)
            return Warn("Chọn mép ngoài hè hoặc để trống LogicalName mép hè nếu không dùng.", _pickEdges);
        if (options.Edges.Any(id => !PersistentState.IsAlive(id, _db)))
            return Warn("Mép ngoài hè không còn hợp lệ. Hãy chọn lại hoặc bỏ chọn.", _pickEdges);
        if (options.Profiles.Any(id => !PersistentState.IsAlive(id, _db)))
            return Warn("Đường đỏ ưu tiên không còn hợp lệ. Hãy chọn lại.", _profiles);
        return true;
    }

    private void ShowPreview()
    {
        InvalidatePreview();
        try
        {
            var options = ReadOptionsFromControls();
            if (!ValidateInput(options)) return;
            using (FormBuilder.WaitCursor(this))
                _rows = CorridorRePhaiV2Service.Preview(_db, options);
            _validCount = _rows.Count(row => row.Valid);
            _results.BeginUpdate();
            try
            {
                foreach (var row in _rows)
                    _results.Items.Add(row.Valid ? row.Text : $"Lỗi: {row.Text}", row.Valid && _checkedKeys.Contains(row.Key));
            }
            finally { _results.EndUpdate(); }
            _previewOptions = options;
            UpdateSummary(_results.CheckedIndices.Count);
            _results.Focus();
        }
        catch (Exception ex)
        {
            InvalidatePreview();
            Warn($"Không thể xem trước góc rẽ.\n{ex.Message}");
        }
    }

    private void OnResultCheck(object? sender, ItemCheckEventArgs e)
    {
        var row = _rows[e.Index];
        if (!row.Valid)
        {
            e.NewValue = CheckState.Unchecked;
            return;
        }
        // ItemCheck xảy ra trước khi WinForms cập nhật CheckedIndices.
        if (_previewOptions == null || e.NewValue == e.CurrentValue) return;
        bool check = e.NewValue == CheckState.Checked;
        if (check) _checkedKeys.Add(row.Key);
        else _checkedKeys.Remove(row.Key);
        UpdateSummary(_results.CheckedIndices.Count + (check ? 1 : -1));
    }

    private void UpdateSummary(int selected)
    {
        _summary.Text = _rows.Length == 0 ? "Không tìm thấy góc rẽ. Kiểm tra bó vỉa và giới hạn tìm tim."
            : $"Đã tích {selected}/{_validCount} góc hợp lệ   •   {_rows.Length - _validCount} dòng lỗi (không thể tích)";
        _execute.Enabled = selected > 0 && _previewOptions != null;
    }

    private void Confirm()
    {
        try
        {
            if (_previewOptions is not { } options) return;
            if (!ValidateInput(options))
            {
                InvalidatePreview();
                return;
            }
            var keys = _results.CheckedIndices.Cast<int>().Select(i => _rows[i])
                .Where(row => row.Valid).Select(row => row.Key).Distinct(StringComparer.Ordinal).ToArray();
            if (keys.Length == 0) return;
            Options = options;
            SelectedKeys = keys;
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex)
        {
            InvalidatePreview();
            Warn($"Không xác nhận được góc rẽ.\n{ex.Message}");
        }
    }

    private bool Warn(string text, Control? field = null)
    {
        MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        field?.Focus();
        return false;
    }
}
