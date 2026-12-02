using System;
using System.Collections.Generic;
using System.Drawing;

using Autodesk.AutoCAD.DatabaseServices;

using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.Gop3DSolid
{
    /// <summary>
    /// Form lệnh AT_Gop_3D_Solid - phần GHI NHỚ THÔNG SỐ (quy tắc GEMINI.md mục 2).
    /// </summary>
    public partial class Gop3DSolidForm
    {
        private static Gop3DSolidOptions _last = new Gop3DSolidOptions();
        private static Size _lastFormSize = Size.Empty;

        private Gop3DSolidOptions ReadOptionsFromControls()
        {
            string customLayer = (cboTargetLayer.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(customLayer)) customLayer = "0";

            return new Gop3DSolidOptions
            {
                SourceScope = (SolidSourceScope)Math.Max(0, cboSourceScope.SelectedIndex),
                SourceIds = new List<ObjectId>(_sourceIds),
                SourceFilterLayerName = DrawingComboBoxes.GetSelectedName(cboFilterLayer),
                IncludeBodies = chkIncludeBodies.Checked,
                SkipHiddenLayers = chkSkipHiddenLayers.Checked,
                UnlockLockedLayers = chkUnlockLockedLayers.Checked,
                GroupingMode = (SolidMergeGroupingMode)Math.Max(0, cboGroupingMode.SelectedIndex),
                OutputLayerMode = (TargetLayerMode)Math.Max(0, cboTargetLayerMode.SelectedIndex),
                TargetLayerName = customLayer,
                OutputColorMode = (TargetColorMode)Math.Max(0, cboTargetColorMode.SelectedIndex),
                DeleteOriginals = chkDeleteOriginals.Checked,
                CopyPropertySets = chkCopyPropertySets.Checked,
                ShiftToLocalOrigin = chkShiftToLocalOrigin.Checked,
                TouchTolerance = (double)nudTouchTolerance.Value,
                MaxMergeSeconds = (int)nudMaxMergeSeconds.Value,
                SelectAfterRun = chkSelectAfterRun.Checked,
                ZoomAfterRun = chkZoomAfterRun.Checked
            };
        }

        private void RestoreLastSettings()
        {
            PersistentState.RestoreFormSize(this, _lastFormSize);

            _sourceIds.Clear();
            _sourceIds.AddRange(PersistentState.FilterAlive(_last.SourceIds, _db));

            int scopeIndex = (int)_last.SourceScope;
            if (scopeIndex == (int)SolidSourceScope.SelectedEntities && _sourceIds.Count == 0)
            {
                scopeIndex = (int)SolidSourceScope.AllInModelSpace;
            }
            cboSourceScope.SelectedIndex = Math.Clamp(scopeIndex, 0, cboSourceScope.Items.Count - 1);

            DrawingComboBoxes.SelectByName(cboFilterLayer, _last.SourceFilterLayerName);
            chkIncludeBodies.Checked = _last.IncludeBodies;
            chkSkipHiddenLayers.Checked = _last.SkipHiddenLayers;
            chkUnlockLockedLayers.Checked = _last.UnlockLockedLayers;

            cboGroupingMode.SelectedIndex = Math.Clamp((int)_last.GroupingMode, 0, cboGroupingMode.Items.Count - 1);
            cboTargetLayerMode.SelectedIndex = Math.Clamp((int)_last.OutputLayerMode, 0, cboTargetLayerMode.Items.Count - 1);

            if (!DrawingComboBoxes.SelectByName(cboTargetLayer, _last.TargetLayerName) &&
                !string.IsNullOrWhiteSpace(_last.TargetLayerName))
            {
                cboTargetLayer.Text = _last.TargetLayerName;
            }

            cboTargetColorMode.SelectedIndex = Math.Clamp((int)_last.OutputColorMode, 0, cboTargetColorMode.Items.Count - 1);

            chkDeleteOriginals.Checked = _last.DeleteOriginals;
            chkCopyPropertySets.Checked = _last.CopyPropertySets;
            chkShiftToLocalOrigin.Checked = _last.ShiftToLocalOrigin;

            PersistentState.SetValueSafe(nudTouchTolerance, (decimal)_last.TouchTolerance);
            PersistentState.SetValueSafe(nudMaxMergeSeconds, _last.MaxMergeSeconds);

            chkSelectAfterRun.Checked = _last.SelectAfterRun;
            chkZoomAfterRun.Checked = _last.ZoomAfterRun;
        }

        private void SaveCurrentSettings()
        {
            _last = ReadOptionsFromControls();
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }
    }
}
