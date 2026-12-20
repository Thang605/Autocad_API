using System;
using Size = System.Drawing.Size;
using System.Globalization;
using System.IO;
using AcPath = System.IO.Path;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil;
using Autodesk.Civil.DatabaseServices;
using Civil3DCsharp;
using MyFirstProject.Extensions;
using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;

namespace MyFirstProject.Menu_form;

public partial class KiemTraTimTuyenForm
{
    private readonly Database _db = A.Db;
    private readonly WinFormsComboBox _survey = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _terrain = DrawingComboBoxes.CreateDropDown();
    private readonly NumericUpDown _step = FormBuilder.Number(.01m, 10000m, 1, 2, .5m);
    private static ObjectId _lastTarget = ObjectId.Null, _lastSurvey = ObjectId.Null, _lastTin = ObjectId.Null;
    private static decimal _lastStep = 1;
    private static Size _lastFormSize;
    private static string _lastFolder = "";
    private ObjectId _checkedId = ObjectId.Null;

    private void BuildSurveyControls()
    {
        FormBuilder.ApplyStandardStyle(this, "Kiểm tra tim tuyến và phạm vi khảo sát", new Size(780, 650));
        var tips = FormBuilder.CreateToolTip(this);
        var save = FormBuilder.ActionButton("Xuất CSV…");
        save.Click += ExportResults;
        foreach (WinFormsButton b in new[] { btnCheck, btnDrawErrors, btnClose, btnPickAlignment, btnViewTable })
        {
            b.MinimumSize = new Size(125, 40);
            b.AutoSize = true;
            b.UseMnemonic = false;
        }
        btnPickAlignment.Text = "Chọn trên hình";
        btnViewTable.Text = "Bảng tra";
        btnDrawErrors.Text = "Vẽ dấu lỗi";
        chkCheckSuperelevation.Text = "Kiểm tra siêu cao tại mặt cắt đạt siêu cao đầy đủ";
        foreach (var c in new[] { cbbAlignments, cbbStandard, cbbDesignSpeed, _survey, _terrain })
        {
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.SelectedIndexChanged += (_, _) => InvalidateReport();
        }
        _step.ValueChanged += (_, _) => InvalidateReport();
        var sources = new FieldGroup("1. Nguồn so sánh • đơn vị mét", tips)
            .AddRow("Tim cần kiểm tra", cbbAlignments, btnPickAlignment, "Lý trình báo cáo thuộc tim này.")
            .AddRow("Tiêu chuẩn", cbbStandard, btnViewTable)
            .AddRow("Vận tốc thiết kế (km/h)", cbbDesignSpeed)
            .AddRow("Tim khảo sát", _survey, tooltip: "Chọn tim cùng tuyến, cùng hệ tọa độ.")
            .AddRow("Bề mặt TIN", _terrain, tooltip: "Chọn địa hình đúng tuyến. Không ngoại suy ngoài biên.")
            .AddRow("Bước lấy mẫu (m)", _step, tooltip: "Kiểm tra thêm hai đầu và các điểm nối hình học.");
        var criteria = new FieldGroup("2. Nội dung kiểm tra", tips);
        foreach (var c in new[] { chkMinRadius, chkMinCurveLength, chkMaxStraightLength,
                     chkStraightBetweenCurves, chkTransitionLength, chkCheckSuperelevation })
        {
            criteria.AddFullRow(c);
            c.CheckedChanged += (_, _) => InvalidateReport();
        }
        foreach (var c in new Control[] { label1, label2, label3, groupBox1 }) c.Dispose();
        var filter = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        chkShowPassed.Text = "Đạt và thông tin";
        chkShowFailed.Text = "Lỗi, cảnh báo và thiếu dữ liệu";
        filter.Controls.AddRange([chkShowPassed, chkShowFailed]);
        dgvResults.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        dgvResults.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
        colDetail.FillWeight = 90;
        colType.HeaderText = "Nội dung";
        var results = new FieldGroup("3. Kết quả theo mẫu • không thay thế thẩm tra thiết kế", tips)
            .AddFullRow(filter).AddFullRow(dgvResults, 200);
        FormBuilder.BuildBody(this, FormBuilder.ButtonBar(btnCheck, save, btnDrawErrors, btnClose),
            sources.Box, criteria.Box, results.Box);
    }

    private void LoadSurveySources()
    {
        var skip = new NamedObjectItem("(Không chọn)", ObjectId.Null);
        DrawingComboBoxes.Fill(_survey, DrawingComboBoxes.GetAlignments(_db).Prepend(skip));
        DrawingComboBoxes.Fill(_terrain, DrawingComboBoxes.GetSurfaces(_db).Prepend(skip));
        _survey.SelectedIndex = _terrain.SelectedIndex = 0;
    }

    private void RestoreSurvey()
    {
        if (PersistentState.IsAlive(_lastSurvey, _db)) DrawingComboBoxes.SelectById(_survey, _lastSurvey);
        if (PersistentState.IsAlive(_lastTin, _db)) DrawingComboBoxes.SelectById(_terrain, _lastTin);
        PersistentState.SetValueSafe(_step, _lastStep);
        PersistentState.RestoreFormSize(this, _lastFormSize);
    }

    private void SaveSurvey()
    {
        _lastTarget = cbbAlignments.SelectedIndex >= 0 ? _alignmentIds[cbbAlignments.SelectedIndex] : ObjectId.Null;
        _lastSurvey = DrawingComboBoxes.GetSelectedId(_survey);
        _lastTin = DrawingComboBoxes.GetSelectedId(_terrain);
        _lastStep = _step.Value;
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }

    private void InvalidateReport()
    {
        _checkedId = ObjectId.Null;
        ErrorResults.Clear();
        dgvResults.Rows.Clear();
    }

    private void RequireCurrent(ObjectId id)
    {
        if (_db != A.Db || !PersistentState.IsAlive(id, _db))
            throw new InvalidOperationException("Bản vẽ hoặc đối tượng đã thay đổi, hãy chọn lại.");
        if (_db.Insunits != UnitsValue.Meters || A.Cdoc.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits != Autodesk.Civil.Settings.DrawingUnitType.Meters)
            throw new InvalidOperationException("Cần bản vẽ và cài đặt Civil theo mét.");
    }

    private T? ReadSource<T>(Transaction tr, ObjectId id) where T : Autodesk.AutoCAD.DatabaseServices.DBObject
    {
        if (id.IsNull) return null;
        RequireCurrent(id);
        return tr.GetObject(id, OpenMode.ForRead) as T ?? throw new InvalidOperationException("Sai loại đối tượng: " + typeof(T).Name);
    }

    private void CheckGeometry(Alignment axis, DesignParameters limits)
    {
        foreach (AlignmentEntity entity in axis.Entities)
        {
            switch (entity)
            {
                case AlignmentArc arc: CheckArc(arc, limits); break;
                case AlignmentLine line: CheckLine(line, limits); break;
                case AlignmentSpiral spiral: CheckSpiral(spiral, limits); break;
                case AlignmentSCS scs:
                    CheckSpiral(scs.SpiralIn, limits);
                    CheckArc(scs.Arc, limits);
                    CheckSpiral(scs.SpiralOut, limits);
                    break;
            }
        }
        if (!chkCheckSuperelevation.Checked) return;
        if (axis.SuperelevationCurves.Count == 0)
            AddResult(false, "Siêu cao", axis.StartingStation, "Chưa có đường cong siêu cao.", "Thiếu dữ liệu");
        foreach (SuperelevationCurve curve in axis.SuperelevationCurves)
        {
            double max = -1, at = curve.StartStation;
            foreach (SuperelevationCriticalStation s in curve.CriticalStations)
            {
                if (s.StationType is not (SuperelevationCriticalStationType.BeginFullSuper or SuperelevationCriticalStationType.EndFullSuper)) continue;
                try
                {
                    double slope = 100 * Math.Max(Math.Abs(s.GetSlope(SuperelevationCrossSegmentType.LeftOutLaneCrossSlope)),
                        Math.Abs(s.GetSlope(SuperelevationCrossSegmentType.RightOutLaneCrossSlope)));
                    if (!double.IsFinite(slope)) throw new InvalidOperationException("Độ dốc không hữu hạn.");
                    if (slope > max) (max, at) = (slope, s.Station);
                }
                catch (Exception ex) { AddResult(false, "Siêu cao", s.Station, ex.Message, "Thiếu dữ liệu"); }
            }
            if (max < 0) AddResult(false, "Siêu cao", at, "Chưa có đủ dữ liệu hai làn ngoài.", "Thiếu dữ liệu");
            else AddResult(max <= limits.MaxSuperelevation + 1e-6, "Siêu cao lớn nhất", at,
                $"Độ dốc {max:F2}%, giới hạn {limits.MaxSuperelevation:F2}%.");
        }
    }

    private void ExportResults(object? sender, EventArgs e)
    {
        if (_checkedId.IsNull || ErrorResults.Count == 0) { MessageBox.Show(this, "Hãy kiểm tra trước khi xuất."); return; }
        using var dialog = new SaveFileDialog { Filter = "Bảng CSV (*.csv)|*.csv", DefaultExt = "csv",
            InitialDirectory = _lastFolder, OverwritePrompt = false, FileName = "KiemTraTim.csv" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            RequireCurrent(_checkedId);
            if (!string.Equals(AcPath.GetExtension(dialog.FileName), ".csv", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Chọn tệp có đuôi .csv.");
            static string Cell(string s) => "\"" + (s.TrimStart().StartsWith('=') || s.TrimStart().StartsWith('+') ||
                s.TrimStart().StartsWith('-') || s.TrimStart().StartsWith('@') ? "'" : "") + s.Replace("\"", "\"\"") + "\"";
            using var output = new StreamWriter(new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(true));
            output.WriteLine("Tim,Tiêu chuẩn,Vận tốc (km/h),Lý trình (m),Trạng thái,Nội dung,Chi tiết");
            foreach (var r in ErrorResults)
                output.WriteLine(string.Join(",", Cell(cbbAlignments.Text), Cell(cbbStandard.Text), cbbDesignSpeed.Text,
                    r.Station.ToString("0.######", CultureInfo.InvariantCulture), Cell(r.Status), Cell(r.Type), Cell(r.Detail)));
            _lastFolder = AcPath.GetDirectoryName(dialog.FileName) ?? "";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Không thể xuất CSV mới"); }
    }
}
