using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;

using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTS.GopNhomCoc
{
    /// <summary>Form lệnh CTS_Gop_Nhom_Coc - phần GHI NHỚ THÔNG SỐ (quy tắc GEMINI.md mục 2).</summary>
    public partial class GopNhomCocForm
    {
        private static GopNhomCocOptions _last = new();
        private static Size _lastFormSize = Size.Empty;

        private GopNhomCocOptions ReadOptionsFromControls()
        {
            var align = cboAlignment.SelectedItem as AlignmentSummaryItem;
            List<SampleLineGroupInfo> checkedGroups = GetCheckedGroupInfos();

            return new GopNhomCocOptions
            {
                AlignmentId = align?.Id ?? ObjectId.Null,
                AlignmentName = align?.Name ?? string.Empty,
                SourceGroupIds = checkedGroups.Select(g => g.Id).ToList(),
                SourceGroupNames = checkedGroups.Select(g => g.Name).ToList(),
                TargetMode = rbTargetNew.Checked ? MergeTargetMode.NewGroup : MergeTargetMode.ExistingGroup,
                TargetGroupId = DrawingComboBoxes.GetSelectedId(cboTargetGroup),
                TargetGroupName = DrawingComboBoxes.GetSelectedName(cboTargetGroup),
                NewGroupName = txtNewGroupName.Text.Trim(),
                DuplicatePolicy = cboDuplicatePolicy.SelectedIndex switch
                {
                    1 => DuplicateStationPolicy.Overwrite,
                    2 => DuplicateStationPolicy.KeepBoth,
                    _ => DuplicateStationPolicy.Skip
                },
                StationTolerance = (double)nudTolerance.Value,
                CopySectionSources = chkCopySources.Checked,
                CopyLabelGroups = chkCopyLabels.Checked,
                DeleteSourceGroups = chkDeleteSources.Checked,
                ZoomAfterRun = chkZoomAfterRun.Checked
            };
        }

        private void RestoreLastSettings()
        {
            _isUpdating = true;
            try
            {
                PersistentState.RestoreFormSize(this, _lastFormSize);

                bool restoredAlignment = false;
                if (PersistentState.IsAlive(_last.AlignmentId, _db))
                {
                    restoredAlignment = SelectAlignmentById(_last.AlignmentId);
                }
                if (!restoredAlignment && !string.IsNullOrWhiteSpace(_last.AlignmentName))
                {
                    for (int i = 0; i < cboAlignment.Items.Count; i++)
                    {
                        if (cboAlignment.Items[i] is AlignmentSummaryItem item &&
                            string.Equals(item.Name, _last.AlignmentName, StringComparison.OrdinalIgnoreCase))
                        {
                            cboAlignment.SelectedIndex = i;
                            restoredAlignment = true;
                            break;
                        }
                    }
                }

                List<ObjectId> aliveSourceGroupIds = PersistentState.FilterAlive(_last.SourceGroupIds, _db);
                ObjectId? preferredTargetId = PersistentState.IsAlive(_last.TargetGroupId, _db) ? _last.TargetGroupId : null;

                ReloadGroupsForSelectedAlignment(
                    aliveSourceGroupIds,
                    _last.SourceGroupNames,
                    preferredTargetId,
                    _last.TargetGroupName);

                rbTargetNew.Checked = _last.TargetMode == MergeTargetMode.NewGroup;
                rbTargetExisting.Checked = _last.TargetMode != MergeTargetMode.NewGroup;

                if (restoredAlignment && !string.IsNullOrWhiteSpace(_last.NewGroupName))
                {
                    txtNewGroupName.Text = _last.NewGroupName;
                }

                int policyIdx = (int)_last.DuplicatePolicy;
                cboDuplicatePolicy.SelectedIndex = policyIdx >= 0 && policyIdx < cboDuplicatePolicy.Items.Count ? policyIdx : 0;
                PersistentState.SetValueSafe(nudTolerance, (decimal)_last.StationTolerance);

                chkCopySources.Checked = _last.CopySectionSources;
                chkCopyLabels.Checked = _last.CopyLabelGroups;
                chkDeleteSources.Checked = _last.DeleteSourceGroups;
                chkZoomAfterRun.Checked = _last.ZoomAfterRun;

                UpdateTargetControlsState();
            }
            finally
            {
                _isUpdating = false;
            }

            RefreshPreview();
        }

        private void SaveCurrentSettings()
        {
            _last = ReadOptionsFromControls();
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }
    }
}
