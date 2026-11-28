using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTS.DichChuyenCoc;

/// <summary>Lưu độc lập lựa chọn, điểm, giá trị và kích thước theo chế độ.</summary>
public partial class DichChuyenCocForm
{
    private static readonly Dictionary<MoveMode, DichChuyenCocOptions> LastModes = new();
    private static readonly Dictionary<MoveMode, Size> LastSizes = new();
    private static MoveMode _lastMode;

    /// <summary>Chụp lựa chọn hiện hành, sao chép mảng ID để tránh thay đổi ngoài ý muốn.</summary>
    private DichChuyenCocOptions ReadOptionsFromControls() =>
        _state with { SourceIds = (ObjectId[])_state.SourceIds.Clone(), Value = (double)_value.Value };

    /// <summary>Ghi nhớ chế độ hiện hành trước khi chuyển hoặc đóng.</summary>
    private void SaveMode()
    {
        LastModes[_state.Mode] = ReadOptionsFromControls();
        LastSizes[_state.Mode] = PersistentState.CaptureFormSize(this, Size);
    }

    /// <summary>Khôi phục chế độ cuối cùng nhưng không khôi phục preview cũ.</summary>
    private void RestoreLastSettings()
    {
        _restoring = true;
        if (!System.Enum.IsDefined(_lastMode)) _lastMode = MoveMode.RelativeValue;
        _mode.SelectedIndex = (int)_lastMode;
        _restoring = false;
        RestoreMode(_lastMode);
    }

    /// <summary>Nếu bất kỳ ID đã lưu mất hiệu lực, xóa toàn bộ tập lựa chọn, không giữ tập con.</summary>
    private void RestoreMode(MoveMode mode)
    {
        _restoring = true;
        _state = LastModes.TryGetValue(mode, out var saved) ? saved : new DichChuyenCocOptions { Mode = mode };
        var ids = _state.SourceIds.Concat(new[] { _state.Reference1, _state.Reference2 }.Where(id => !id.IsNull));
        bool cleared = _state.DatabaseIdentity != _databaseIdentity || ids.Any(id => !PersistentState.IsAlive(id, _db));
        if (cleared)
            _state = _state with { SourceIds = System.Array.Empty<ObjectId>(), Reference1 = ObjectId.Null,
                Reference2 = ObjectId.Null, HasPoints = false, Point1 = default, Point2 = default };
        _state = _state with { DatabaseIdentity = _databaseIdentity, SourceIds = (ObjectId[])_state.SourceIds.Clone() };
        PersistentState.SetValueSafe(_value, (decimal)_state.Value);
        if (LastSizes.TryGetValue(mode, out var size)) PersistentState.RestoreFormSize(this, size);
        _restoring = false;
        UpdateSummary();
        InvalidatePreview();
        if (cleared) _status.Text = "Lựa chọn/điểm cũ khác bản vẽ hoặc không còn hợp lệ; hãy chọn lại.";
    }

    /// <summary>Lưu tất cả thông số khi đóng hộp thoại.</summary>
    private void SaveCurrentSettings()
    {
        SaveMode();
        _lastMode = _state.Mode;
    }
}
