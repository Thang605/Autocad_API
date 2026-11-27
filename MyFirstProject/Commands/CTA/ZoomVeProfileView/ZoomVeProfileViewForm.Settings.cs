using System.Drawing;

using Autodesk.AutoCAD.DatabaseServices;

using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTA.ZoomVeProfileView
{
    /// <summary>
    /// Form lệnh CTA_Zoom_Ve_ProfileView - phần GHI NHỚ THÔNG SỐ (quy tắc GEMINI.md mục 2).
    /// </summary>
    public partial class ZoomVeProfileViewForm
    {
        private static ZoomVeProfileViewOptions _last = new ZoomVeProfileViewOptions();
        private static Size _lastFormSize = Size.Empty;

        private ZoomVeProfileViewOptions ReadOptionsFromControls()
        {
            ObjectId currentPvId = ObjectId.Null;
            if (PersistentState.IsAlive(_lastZoomedProfileViewId, _db))
            {
                currentPvId = _lastZoomedProfileViewId;
            }
            else if (dgvProfileViews.CurrentRow?.Tag is ProfileViewInfo info)
            {
                currentPvId = info.Id;
            }

            return new ZoomVeProfileViewOptions
            {
                AlignmentId = DrawingComboBoxes.GetSelectedId(cboAlignment),
                AlignmentName = DrawingComboBoxes.GetSelectedName(cboAlignment),
                LastProfileViewId = currentPvId,
                Margin = (double)nudMargin.Value,
                SelectAfterZoom = chkSelectAfterZoom.Checked,
                CloseAfterZoom = chkCloseAfterZoom.Checked
            };
        }

        private void RestoreLastSettings()
        {
            PersistentState.RestoreFormSize(this, _lastFormSize);

            if (PersistentState.IsAlive(_last.AlignmentId, _db))
            {
                DrawingComboBoxes.SelectById(cboAlignment, _last.AlignmentId);
            }
            else
            {
                DrawingComboBoxes.SelectByName(cboAlignment, _last.AlignmentName);
            }

            _lastZoomedProfileViewId = PersistentState.IsAlive(_last.LastProfileViewId, _db)
                ? _last.LastProfileViewId
                : ObjectId.Null;

            PersistentState.SetValueSafe(nudMargin, (decimal)_last.Margin);
            chkSelectAfterZoom.Checked = _last.SelectAfterZoom;
            chkCloseAfterZoom.Checked = _last.CloseAfterZoom;
        }

        private void SaveCurrentSettings()
        {
            Options = ReadOptionsFromControls();
            _last = Options;
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }
    }
}
