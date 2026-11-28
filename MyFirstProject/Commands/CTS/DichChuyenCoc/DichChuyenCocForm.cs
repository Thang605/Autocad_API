using System;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;
using Civil3DCsharp;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTS.DichChuyenCoc;

/// <summary>Một hộp thoại chọn đầu vào, xem trước rồi thực hiện dịch cọc.</summary>
public partial class DichChuyenCocForm : Form
{
    private readonly Database _db;
    private readonly ObjectId _databaseIdentity;
    private readonly Editor _ed;
    private DichChuyenCocOptions _state = new();
    private MovePreview? _preview;
    private bool _restoring;
    private readonly ToolTip _toolTip = new();

    /// <summary>Khởi tạo giao diện và khôi phục thông số riêng từng chế độ.</summary>
    public DichChuyenCocForm(Database db, Editor ed)
    {
        _db = db; _ed = ed; _databaseIdentity = db.BlockTableId;
        BuildLayout();
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }

    /// <summary>Giải phóng tooltip thuộc quyền sở hữu form.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing) _toolTip.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>Thay chế độ, giữ độc lập các lựa chọn trước đó.</summary>
    private void ChangeMode()
    {
        if (_restoring || _mode.SelectedIndex < 0) return;
        SaveMode();
        RestoreMode((MoveMode)_mode.SelectedIndex);
    }

    /// <summary>Xóa preview khi đầu vào thay đổi, bắt buộc xem lại trước khi ghi.</summary>
    private void InvalidatePreview()
    {
        _preview = null;
        _execute.Enabled = false;
        _grid.Rows.Clear();
        _status.Text = "Chưa xem trước hoặc đầu vào đã thay đổi.";
    }

    /// <summary>Chọn tập cọc đích; hủy chọn giữ nguyên tập cũ.</summary>
    private void PickTargets()
    {
        RunUi(() =>
        {
            using var interaction = _ed.StartUserInteraction(this);
            var result = _ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các cọc cần dịch: " });
            if (result.Status != PromptStatus.OK) return;
            ObjectId[] ids = result.Value.GetObjectIds();
            ValidatePickedLines(ids);
            _state = _state with { SourceIds = ids };
            UpdateSummary();
            InvalidatePreview();
        });
    }

    /// <summary>Kiểm tra lựa chọn là SampleLine cùng tuyến trước khi nhận.</summary>
    private void ValidatePickedLines(ObjectId[] ids)
    {
        using var tr = _db.TransactionManager.StartTransaction();
        ObjectId alignment = ObjectId.Null;
        foreach (ObjectId id in ids)
        {
            if (!PersistentState.IsAlive(id, _db) || tr.GetObject(id, OpenMode.ForRead) is not SampleLine line)
                throw new ArgumentException("Chỉ được chọn cọc SampleLine trong bản vẽ hiện hành.");
            ObjectId parent = line.GetParentAlignmentId();
            if (!alignment.IsNull && alignment != parent) throw new ArgumentException("Các cọc phải cùng một tuyến.");
            alignment = parent;
        }
        tr.Commit();
    }

    /// <summary>Chọn cọc mốc hoặc tham chiếu, không thêm vào danh sách cọc đích.</summary>
    private void PickReference(bool second)
    {
        RunUi(() =>
        {
            using var interaction = _ed.StartUserInteraction(this);
            var prompt = new PromptEntityOptions("\nChọn cọc tham chiếu: ");
            prompt.SetRejectMessage("\nChỉ chọn SampleLine.");
            prompt.AddAllowedClass(typeof(SampleLine), true);
            var result = _ed.GetEntity(prompt);
            if (result.Status != PromptStatus.OK) return;
            _state = second ? _state with { Reference2 = result.ObjectId } : _state with { Reference1 = result.ObjectId };
            UpdateSummary();
            InvalidatePreview();
        });
    }

    /// <summary>Nhận đủ hai điểm WCS cùng lúc; hủy ở bất kỳ bước nào giữ nguyên.</summary>
    private void PickPoints()
    {
        RunUi(() =>
        {
            using var interaction = _ed.StartUserInteraction(this);
            var first = _ed.GetPoint("\nChọn điểm thứ nhất: ");
            if (first.Status != PromptStatus.OK) return;
            var second = _ed.GetPoint("\nChọn điểm thứ hai: ");
            if (second.Status != PromptStatus.OK) return;
            _state = _state with { Point1 = first.Value,
                Point2 = second.Value, HasPoints = true };
            UpdateSummary();
            InvalidatePreview();
        });
    }

    /// <summary>Tạo bảng xem trước chỉ đọc từ dữ liệu hiện hành.</summary>
    private void ShowPreview()
    {
        InvalidatePreview();
        RunUi(() =>
        {
            _state = ReadOptionsFromControls();
            var preview = DichChuyenCocService.Preview(_db, _state);
            foreach (var row in preview.Rows)
                _grid.Rows.Add(row.Name, row.OldStation.ToString("F3"), row.NewStation.ToString("F3"), "Hợp lệ");
            _preview = preview;
            _execute.Enabled = true;
            _status.Text = $"{preview.Rows.Count} cọc hợp lệ. Chỉ các cọc đích được dịch; cọc tham chiếu không tự được thêm.";
        });
    }

    /// <summary>Thực hiện đúng preview hiện có; lỗi luôn yêu cầu xem lại.</summary>
    private void ExecutePreview()
    {
        if (_preview == null) return;
        var shown = _preview;
        RunUi(() =>
        {
            try
            {
                int count = DichChuyenCocService.Execute(_db, ReadOptionsFromControls(), shown);
                _ed.WriteMessage($"\n[CTS_Dich_Chuyen_Coc] Đã dịch {count} cọc.");
                DialogResult = DialogResult.OK;
                Close();
            }
            finally { InvalidatePreview(); }
        });
    }

    /// <summary>Báo lỗi ngoài transaction và kết thúc con trỏ bận.</summary>
    private void RunUi(Action action)
    {
        try { UseWaitCursor = true; DichChuyenCocService.EnsureActiveDrawing(_db, _databaseIdentity); action(); }
        catch (Exception ex)
        {
            InvalidatePreview();
            _status.Text = ex.Message;
            MessageBox.Show(this, ex.Message, "Dịch chuyển cọc", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { UseWaitCursor = false; }
    }
}

