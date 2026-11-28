using System;
using System.Collections.Generic;
using System.Drawing;

using Autodesk.AutoCAD.DatabaseServices;

using MyFirstProject.Commands.AT.KiemTraPropertySet.Core;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.KiemTraPropertySet
{
    /// <summary>
    /// Form lệnh AT_Kiem_Tra_Property_Set_Giong_Nhau - phần GHI NHỚ THÔNG SỐ.
    /// </summary>
    public partial class KiemTraPropertySetForm
    {
        private static KiemTraPropertySetOptions _last = new();
        private static Size _lastFormSize = Size.Empty;
        private static int _lastMainSplitter = MainPanelMinWidth;
        private static int _lastResultSplitter = 250;

        private int _pendingMainSplitter = MainPanelMinWidth;
        private int _pendingResultSplitter = 250;

        private KiemTraPropertySetOptions ReadOptionsFromControls()
        {
            var selectedPs = new List<string>();
            for (int i = 0; i < clbPropertySets.Items.Count; i++)
            {
                if (clbPropertySets.GetItemChecked(i) && clbPropertySets.Items[i] is PropertySetChecklistItem item)
                {
                    selectedPs.Add(item.Meta.Name);
                }
            }

            var selectedProps = new List<string>();
            for (int i = 0; i < clbProperties.Items.Count; i++)
            {
                if (clbProperties.GetItemChecked(i) && clbProperties.Items[i] is PropertyFieldChecklistItem item)
                {
                    selectedProps.Add(item.Meta.Key);
                }
            }

            bool allPsChecked = clbPropertySets.Items.Count > 0 && selectedPs.Count == clbPropertySets.Items.Count;
            bool allPropsChecked = clbProperties.Items.Count > 0 && selectedProps.Count == clbProperties.Items.Count;

            return new KiemTraPropertySetOptions
            {
                ScopeMode = cboScope.SelectedIndex == 1 ? PropertyScopeMode.SelectedObjects : PropertyScopeMode.ModelSpace,
                SourceIds = new List<ObjectId>(_sourceIds),
                LayerFilter = cboLayerFilter.SelectedIndex > 0 ? DrawingComboBoxes.GetSelectedName(cboLayerFilter) : "",
                EntityTypeFilter = cboEntityTypeFilter.SelectedIndex > 0 ? DrawingComboBoxes.GetSelectedName(cboEntityTypeFilter) : "",
                CheckMode = cboCheckMode.SelectedIndex == 1 ? PropertyCheckMode.CompareWithSample : PropertyCheckMode.GroupBySimilarity,
                SampleObjectId = _sampleObjectId,
                CompareLevel = cboCompareLevel.SelectedIndex == 1 ? PropertyCompareLevel.PropertySetNamesOnly : PropertyCompareLevel.PropertySetAndValues,
                SelectedPropertySetNames = selectedPs,
                FilterBySelectedPropertySets = clbPropertySets.Items.Count > 0 && !allPsChecked,
                SelectedPropertyKeys = selectedProps,
                FilterBySelectedProperties = clbProperties.Items.Count > 0 && !allPropsChecked,
                IgnoreCase = chkIgnoreCase.Checked,
                TrimWhitespace = chkTrimWhitespace.Checked,
                IgnoreAutomaticProperties = chkIgnoreAutoProps.Checked,
                IncludeObjectsWithoutPropertySet = chkIncludeWithoutPs.Checked,
                NumericTolerance = (double)nudTolerance.Value,
                ResultFilter = (ResultGroupFilterMode)Math.Max(0, cboResultFilter.SelectedIndex),
                ZoomOnSelectAndClose = chkZoomOnSelectClose.Checked
            };
        }

        private void RestoreLastSettings()
        {
            _isRestoringSettings = true;
            try
            {
                PersistentState.RestoreFormSize(this, _lastFormSize);
                _pendingMainSplitter = _lastMainSplitter;
                _pendingResultSplitter = _lastResultSplitter;

                _sourceIds.Clear();
                if (_initialPickFirstIds.Count > 0)
                {
                    _sourceIds.AddRange(PersistentState.FilterAlive(_initialPickFirstIds, _db));
                    cboScope.SelectedIndex = 1;
                    _autoRunOnShown = _sourceIds.Count > 0;
                }
                else
                {
                    _sourceIds.AddRange(PersistentState.FilterAlive(_last.SourceIds, _db));
                    cboScope.SelectedIndex = _last.ScopeMode == PropertyScopeMode.SelectedObjects ? 1 : 0;
                }

                _sampleObjectId = PersistentState.IsAlive(_last.SampleObjectId, _db) ? _last.SampleObjectId : ObjectId.Null;

                if (!string.IsNullOrWhiteSpace(_last.LayerFilter))
                    DrawingComboBoxes.SelectByName(cboLayerFilter, _last.LayerFilter);
                else if (cboLayerFilter.Items.Count > 0)
                    cboLayerFilter.SelectedIndex = 0;

                if (!string.IsNullOrWhiteSpace(_last.EntityTypeFilter))
                    DrawingComboBoxes.SelectByName(cboEntityTypeFilter, _last.EntityTypeFilter);
                else if (cboEntityTypeFilter.Items.Count > 0)
                    cboEntityTypeFilter.SelectedIndex = 0;

                cboCheckMode.SelectedIndex = _last.CheckMode == PropertyCheckMode.CompareWithSample ? 1 : 0;
                cboCompareLevel.SelectedIndex = _last.CompareLevel == PropertyCompareLevel.PropertySetNamesOnly ? 1 : 0;

                chkIgnoreCase.Checked = _last.IgnoreCase;
                chkTrimWhitespace.Checked = _last.TrimWhitespace;
                chkIgnoreAutoProps.Checked = _last.IgnoreAutomaticProperties;
                chkIncludeWithoutPs.Checked = _last.IncludeObjectsWithoutPropertySet;
                chkZoomOnSelectClose.Checked = _last.ZoomOnSelectAndClose;
                PersistentState.SetValueSafe(nudTolerance, (decimal)_last.NumericTolerance);

                int filterIdx = (int)_last.ResultFilter;
                cboResultFilter.SelectedIndex = (filterIdx >= 0 && filterIdx < cboResultFilter.Items.Count) ? filterIdx : 0;

                RestoreChecklistSelections();
                UpdateSourceSummary();
                UpdateSampleSummary();
                UpdateControlStates();
            }
            finally
            {
                _isRestoringSettings = false;
            }
        }

        private void RestoreChecklistSelections()
        {
            if (clbPropertySets.Items.Count > 0)
            {
                bool useSavedPs = _last.FilterBySelectedPropertySets && _last.SelectedPropertySetNames.Count > 0;
                var savedPs = new HashSet<string>(_last.SelectedPropertySetNames, StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < clbPropertySets.Items.Count; i++)
                {
                    if (clbPropertySets.Items[i] is PropertySetChecklistItem item)
                    {
                        bool isChecked = !useSavedPs || savedPs.Contains(item.Meta.Name);
                        clbPropertySets.SetItemChecked(i, isChecked);
                    }
                }
            }

            HashSet<string>? preferredProps = _last.FilterBySelectedProperties
                ? new HashSet<string>(_last.SelectedPropertyKeys, StringComparer.OrdinalIgnoreCase)
                : null;
            PopulatePropertyChecklist(preferredProps);
        }

        private void SaveCurrentSettings()
        {
            _last = ReadOptionsFromControls();
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
            if (WindowState == FormWindowState.Normal && IsHandleCreated && splitMain.Width > 100 && splitResults.Height > 100)
            {
                // Persist logical pixels so a different monitor DPI cannot crush either panel.
                _lastMainSplitter = (int)Math.Round(splitMain.SplitterDistance * 96d / DeviceDpi);
                _lastResultSplitter = (int)Math.Round(splitResults.SplitterDistance * 96d / DeviceDpi);
            }
        }
    }
}
