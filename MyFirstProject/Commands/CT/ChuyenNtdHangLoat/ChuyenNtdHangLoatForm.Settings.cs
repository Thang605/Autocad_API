using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CT.ChuyenNtdHangLoat;

internal sealed partial class ChuyenNtdHangLoatForm
{
    private static Size _lastFormSize = new(1220, 730);
    private static string[] _lastTemplates = [];
    private static string _lastTemplate = "";
    private static ChuyenNtdHangLoatOptions[] _lastRows = [];
    private static ObjectId[] _lastPickSpaces = [];
    private static int _lastRow;
    private static int _lastColumn;

    private void SaveCurrentSettings()
    {
        _grid.EndEdit();
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        _lastTemplates = _template.Items.Cast<string>().ToArray();
        _lastTemplate = DrawingComboBoxes.GetSelectedName(_template);
        _lastRows = _grid.Rows.Cast<DataGridViewRow>().Select(ReadRow).ToArray();
        _lastPickSpaces = _grid.Rows.Cast<DataGridViewRow>()
            .Select(row => row.Tag is ObjectId id ? id : ObjectId.Null).ToArray();
        _lastRow = _grid.CurrentCell?.RowIndex ?? 0;
        _lastColumn = _grid.CurrentCell?.ColumnIndex ?? 0;
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        DrawingComboBoxes.Fill(_template, _lastTemplates, _lastTemplate);
        for (int i = 0; i < _lastRows.Length; i++)
        {
            var item = _lastRows[i];
            ObjectId space = _lastPickSpaces[i];
            if (!space.IsNull && !PersistentState.IsAlive(space, _ed.Document.Database))
            {
                item = item with { East = "", North = "", Azimuth = "" };
                space = ObjectId.Null;
                _log.AppendText($"\r\nHàng {i + 1}: bản vẽ đã đổi, cần chọn lại gốc và hướng.");
            }
            AddRow(item).Tag = space;
        }
        if (_lastRows.Length != 0) _grid.CurrentCell = _grid.Rows[_lastRow].Cells[_lastColumn];
    }

    private DataGridViewRow AddRow(ChuyenNtdHangLoatOptions item)
    {
        var index = _grid.Rows.Add(item.Route, "Chưa chạy", item.Input, item.Cad, item.Handle,
            item.Full, item.Verify, item.Local, item.East, item.North,
            item.Azimuth, item.SplitSteps, item.Template, item.Output);
        var row = _grid.Rows[index];
        row.HeaderCell.Value = (index + 1).ToString();
        UpdateOrigin(row);
        return row;
    }

    private static ChuyenNtdHangLoatOptions ReadRow(DataGridViewRow row)
    {
        string Value(string field) => row.Cells[field].Value?.ToString() ?? "";
        return new(Value("Input"), Value("Route"), Value("Template"), Value("Output"), Value("East"),
            Value("North"), Value("Azimuth"), row.Cells["Local"].Value is true, row.Cells["Split"].Value is true,
            Value("Cad"), Value("Handle"), row.Cells["Full"].Value is true, row.Cells["Verify"].Value is true);
    }
}
