using System;
using System.Collections.Generic;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Civil;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil;
using Autodesk.Civil.DatabaseServices;
using Civil3DCsharp;
using MyFirstProject.Extensions;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using Acad = Autodesk.AutoCAD.ApplicationServices;

namespace MyFirstProject.Menu_form
{
    public partial class KiemTraTimTuyenForm : Form
    {
        private List<ObjectId> _alignmentIds = new List<ObjectId>();
        private IDesignStandard _currentStandard = null!;
        public List<CheckResult> ErrorResults { get; private set; } = new List<CheckResult>();

        // Bộ nhớ lưu các lựa chọn ở lần chạy trước
        private static string _lastStandardName = "";
        private static string _lastAlignmentName = "";
        private static string _lastDesignSpeed = "";

        private static bool _lastChkMinRadius = true;
        private static bool _lastChkMinCurveLength = true;
        private static bool _lastChkMaxStraightLength = true;
        private static bool _lastChkStraightBetweenCurves = true;
        private static bool _lastChkTransitionLength = true;
        private static bool _lastChkCheckSuperelevation = true;

        private static bool _lastChkShowPassed = true;
        private static bool _lastChkShowFailed = true;

        public KiemTraTimTuyenForm()
        {
            InitializeComponent();
            BuildSurveyControls();
            FormClosing += (s, e) => SaveCurrentSettings();
        }

        private void KiemTraTimTuyenForm_Load(object sender, EventArgs e)
        {
            LoadAlignments();

            var standards = StandardFactory.GetAllStandards();
            cbbStandard.DataSource = standards;
            cbbStandard.DisplayMember = "StandardName";

            LoadSurveySources();
            RestoreLastSettings();
        }

        private void RestoreLastSettings()
        {
            try
            {
                if (!string.IsNullOrEmpty(_lastStandardName))
                {
                    for (int i = 0; i < cbbStandard.Items.Count; i++)
                    {
                        var std = cbbStandard.Items[i] as IDesignStandard;
                        if (std != null && std.StandardName == _lastStandardName)
                        {
                            cbbStandard.SelectedIndex = i;
                            break;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(_lastDesignSpeed))
                {
                    int idx = cbbDesignSpeed.Items.IndexOf(_lastDesignSpeed);
                    if (idx >= 0) cbbDesignSpeed.SelectedIndex = idx;
                }

                if (PersistentState.IsAlive(_lastTarget, _db) && !string.IsNullOrEmpty(_lastAlignmentName))
                {
                    int idx = cbbAlignments.Items.IndexOf(_lastAlignmentName);
                    if (idx >= 0) cbbAlignments.SelectedIndex = idx;
                }

                chkMinRadius.Checked = _lastChkMinRadius;
                chkMinCurveLength.Checked = _lastChkMinCurveLength;
                chkMaxStraightLength.Checked = _lastChkMaxStraightLength;
                chkStraightBetweenCurves.Checked = _lastChkStraightBetweenCurves;
                chkTransitionLength.Checked = _lastChkTransitionLength;
                chkCheckSuperelevation.Checked = _lastChkCheckSuperelevation;

                chkShowPassed.Checked = _lastChkShowPassed;
                chkShowFailed.Checked = _lastChkShowFailed;
                RestoreSurvey();
            }
            catch { }
        }

        private void SaveCurrentSettings()
        {
            try
            {
                if (cbbStandard.SelectedItem is IDesignStandard std)
                    _lastStandardName = std.StandardName;

                if (cbbAlignments.SelectedItem != null)
                    _lastAlignmentName = cbbAlignments.SelectedItem.ToString() ?? "";

                if (cbbDesignSpeed.SelectedItem != null)
                    _lastDesignSpeed = cbbDesignSpeed.SelectedItem.ToString() ?? "";

                _lastChkMinRadius = chkMinRadius.Checked;
                _lastChkMinCurveLength = chkMinCurveLength.Checked;
                _lastChkMaxStraightLength = chkMaxStraightLength.Checked;
                _lastChkStraightBetweenCurves = chkStraightBetweenCurves.Checked;
                _lastChkTransitionLength = chkTransitionLength.Checked;
                _lastChkCheckSuperelevation = chkCheckSuperelevation.Checked;

                _lastChkShowPassed = chkShowPassed.Checked;
                _lastChkShowFailed = chkShowFailed.Checked;
                SaveSurvey();
            }
            catch { }
        }

        private void cbbStandard_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (cbbStandard.SelectedIndex < 0) return;
            if (cbbStandard.SelectedItem is not IDesignStandard selected) return;
            _currentStandard = selected;

            cbbDesignSpeed.Items.Clear();
            foreach (var speed in _currentStandard.SupportedSpeeds)
            {
                cbbDesignSpeed.Items.Add(speed.ToString());
            }

            if (cbbDesignSpeed.Items.Count > 0)
            {
                int idx = cbbDesignSpeed.Items.IndexOf("60");
                if (idx >= 0) cbbDesignSpeed.SelectedIndex = idx;
                else cbbDesignSpeed.SelectedIndex = 0;
            }
        }

        private void LoadAlignments()
        {
            cbbAlignments.Items.Clear();
            _alignmentIds.Clear();

            try
            {
                using (var tr = A.Db.TransactionManager.StartTransaction())
                {
                    var alignmentIds = A.Cdoc.GetAlignmentIds();
                    foreach (ObjectId id in alignmentIds)
                    {
                        var align = tr.GetObject(id, OpenMode.ForRead) as Alignment;
                        if (align != null && !align.IsConnectedAlignment)
                        {
                            cbbAlignments.Items.Add(align.Name);
                            _alignmentIds.Add(id);
                        }
                    }
                    tr.Commit();
                }

                if (cbbAlignments.Items.Count > 0)
                    cbbAlignments.SelectedIndex = 0;
            }
            catch (Exception)
            {
                A.Ed.WriteMessage($"\nLỗi tải Alignment.");
            }
        }

        private void btnPickAlignment_Click(object sender, EventArgs e)
        {
            try
            {
                using var interaction = A.Ed.StartUserInteraction(Handle);
                var id = UserInput.GAlignmentId("\nChọn tim tuyến: ");
                if (id.IsNull) return;
                int index = _alignmentIds.IndexOf(id);
                if (index >= 0) cbbAlignments.SelectedIndex = index;
                else MessageBox.Show("Tim không nằm trong danh sách kiểm tra.");
            }
            catch (Exception ex) { A.Ed.WriteMessage("\nChọn tim: " + ex.Message); }
        }

        private void btnCheck_Click(object sender, EventArgs e)
        {
            if (cbbAlignments.SelectedIndex < 0)
            {
                MessageBox.Show("Vui lòng chọn Alignment.");
                return;
            }

            if (cbbStandard.SelectedIndex < 0 || cbbDesignSpeed.SelectedIndex < 0)
            {
                MessageBox.Show("Vui lòng chọn tiêu chuẩn và vận tốc thiết kế.");
                return;
            }

            if (!int.TryParse(cbbDesignSpeed.Text, out int speed)) return;
            var parameters = _currentStandard.GetParameters(speed);
            ObjectId alignId = _alignmentIds[cbbAlignments.SelectedIndex];

            ErrorResults.Clear();
            dgvResults.Rows.Clear();

            try
            {
                RequireCurrent(alignId);
                using var busy = FormBuilder.WaitCursor(this);
                using var tr = _db.TransactionManager.StartTransaction();
                var align = (Alignment)tr.GetObject(alignId, OpenMode.ForRead);
                RoadAuditReader.Validate(align);
                var surveyId = DrawingComboBoxes.GetSelectedId(_survey);
                var tinId = DrawingComboBoxes.GetSelectedId(_terrain);
                if (surveyId == alignId) throw new InvalidOperationException("Cần chọn một tim khảo sát khác tim kiểm tra.");
                var survey = ReadSource<Alignment>(tr, surveyId);
                var tin = ReadSource<TinSurface>(tr, tinId);
                CheckGeometry(align, parameters);
                foreach (var issue in RoadAuditReader.Read(align, survey, tin, (double)_step.Value,
                    chkStraightBetweenCurves.Checked, parameters))
                    AddResult(issue.Level is "Đạt" or "Thông tin", issue.Kind, issue.Station, issue.Detail, issue.Level);
                tr.Abort(); // Không lưu hiệu ứng phụ của các thuộc tính siêu cao.
                _checkedId = alignId;
                UpdateGrid();
            }
            catch (Exception ex)
            {
                InvalidateReport();
                MessageBox.Show(this, ex.Message, "Không thể kiểm tra tim");
            }
        }

        private void chkFilter_CheckedChanged(object sender, EventArgs e)
        {
            UpdateGrid();
        }

        private void UpdateGrid()
        {
            dgvResults.Rows.Clear();
            foreach (var res in ErrorResults)
            {
                if (res.IsPassed && !chkShowPassed.Checked) continue;
                if (!res.IsPassed && !chkShowFailed.Checked) continue;

                dgvResults.Rows.Add(res.Status, res.Type, $"Km{Math.Floor(res.Station / 1000):0}+{res.Station % 1000:000.00}", res.Detail);
            }
        }

        private void AddResult(bool isPassed, string type, double station, string detail, string? status = null)
        {
            ErrorResults.Add(new CheckResult { IsPassed = isPassed, Status = status ?? (isPassed ? "Đạt" : "Lỗi"), Type = type, Station = station, Detail = detail });
        }

        private void btnDrawErrors_Click(object sender, EventArgs e)
        {
            if (ErrorResults.Count == 0 || cbbAlignments.SelectedIndex < 0) return;

            ObjectId alignId = _alignmentIds[cbbAlignments.SelectedIndex];

            try
            {
                RequireCurrent(alignId);
                if (_checkedId != alignId) throw new InvalidOperationException("Hãy kiểm tra lại tim trước khi đánh dấu.");
                var stations = ErrorResults.Where(r => r.Status is "Lỗi" or "Cảnh báo").Select(r => r.Station).Distinct().ToArray();
                if (stations.Length == 0) return;
                using var tr = _db.TransactionManager.StartTransaction();
                var align = (Alignment)tr.GetObject(alignId, OpenMode.ForRead);
                RoadAuditReader.Validate(align);
                var space = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(_db), OpenMode.ForWrite);
                foreach (double station in stations)
                {
                    double x = 0, y = 0;
                    align.PointLocation(station, 0, ref x, ref y);
                    using var circle = new Circle { Center = new Autodesk.AutoCAD.Geometry.Point3d(x, y, 0), Radius = 20, ColorIndex = 1 };
                    space.AppendEntity(circle);
                    tr.AddNewlyCreatedDBObject(circle, true);
                }
                tr.Commit();
                A.Ed.WriteMessage($"\nĐã đánh dấu {stations.Length} vị trí.");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Không thể đánh dấu"); }
        }

        private void btnClose_Click(object sender, EventArgs e)
        {
            this.Close();
        }

        private void cbbDesignSpeed_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (cbbDesignSpeed.SelectedIndex < 0) return;

            if (!int.TryParse(cbbDesignSpeed.Text, out int speed)) return;
            var parameters = _currentStandard.GetParameters(speed);

            chkMinRadius.Text = $"Bán kính đường cong tối thiểu (R >= {parameters.MinRadiusNormal}m)";
            chkMinCurveLength.Text = $"Chiều dài đường cong tối thiểu (K >= {parameters.MinCurveLength}m)";
            chkMaxStraightLength.Text = $"Chiều dài đường thẳng tối đa (L <= {parameters.MaxStraightLength}m)";
            chkStraightBetweenCurves.Text = $"Đoạn chêm: cùng chiều {parameters.MinStraightLengthSameDirection} m, ngược chiều {parameters.MinStraightLengthReverseDirection} m";
            chkTransitionLength.Text = $"Chiều dài cong chuyển tiếp tối thiểu (Ls >= {parameters.MinTransitionCurveLength}m)";
        }

        private void btnViewTable_Click(object sender, EventArgs e)
        {
            if (cbbDesignSpeed.SelectedIndex < 0) return;

            if (!int.TryParse(cbbDesignSpeed.Text, out int speed)) return;

            var allStandards = StandardFactory.GetAllStandards();

            using (var form = new StandardComparisonForm(speed, allStandards))
            {
                form.ShowDialog();
            }
        }

        private void CheckArc(dynamic arc, DesignParameters parameters)
        {
            if (arc == null) return;
            if (chkMinRadius.Checked)
            {
                double radius = arc.Radius;
                if (RoadAudit.Below(radius, parameters.MinRadiusLimit))
                {
                    AddResult(false, "Bán kính cong", arc.StartStation, $"R = {arc.Radius:F2} < {parameters.MinRadiusLimit} (Giới hạn)");
                }
                else if (RoadAudit.Below(radius, parameters.MinRadiusNormal))
                {
                    AddResult(false, "Bán kính cong", arc.StartStation, $"R = {arc.Radius:F2} < {parameters.MinRadiusNormal} (Thông thường)", "Cảnh báo");
                }
                else
                {
                    AddResult(true, "Bán kính cong", arc.StartStation, $"R = {arc.Radius:F2} >= {parameters.MinRadiusNormal}");
                }
            }

            if (chkMinCurveLength.Checked)
            {
                double length = arc.Length;
                if (RoadAudit.Below(length, parameters.MinCurveLength))
                {
                    AddResult(false, "Chiều dài cong", arc.StartStation, $"L = {arc.Length:F2} < {parameters.MinCurveLength}");
                }
                else
                {
                    AddResult(true, "Chiều dài cong", arc.StartStation, $"L = {arc.Length:F2} >= {parameters.MinCurveLength}");
                }
            }
        }

        private void CheckSpiral(dynamic spiral, DesignParameters parameters)
        {
            if (spiral == null) return;
            if (chkTransitionLength.Checked)
            {
                double length = spiral.Length;
                if (RoadAudit.Below(length, parameters.MinTransitionCurveLength))
                {
                    AddResult(false, "Cong chuyển tiếp", spiral.StartStation, $"Ls = {spiral.Length:F2} < {parameters.MinTransitionCurveLength}");
                }
                else
                {
                    AddResult(true, "Cong chuyển tiếp", spiral.StartStation, $"Ls = {spiral.Length:F2} >= {parameters.MinTransitionCurveLength}");
                }
            }
        }

        private void CheckLine(dynamic line, DesignParameters parameters)
        {
            if (line == null) return;
            if (chkMaxStraightLength.Checked)
            {
                double length = line.Length;
                if (RoadAudit.Below(parameters.MaxStraightLength, length))
                {
                    AddResult(false, "Đường thẳng tối đa", line.StartStation, $"L = {line.Length:F2} > {parameters.MaxStraightLength}");
                }
                else
                {
                    AddResult(true, "Đường thẳng tối đa", line.StartStation, $"L = {line.Length:F2} <= {parameters.MaxStraightLength}");
                }
            }
        }
    }

    public class CheckResult
    {
        public string Status { get; set; } = "";
        public string Type { get; set; } = "";
        public double Station { get; set; }
        public string Detail { get; set; } = "";
        public bool IsPassed { get; set; }
    }
}
