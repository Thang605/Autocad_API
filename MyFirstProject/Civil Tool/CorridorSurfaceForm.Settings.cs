using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Extensions;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Civil_Tool;

public partial class CorridorSurfaceForm
{
    /// <summary>Session values for one mode; IDs are restored only in their original database.</summary>
    private sealed class Settings
    {
        public ObjectId DatabaseIdentity;
        public ObjectId[] Corridors = [];
        public ObjectId TopStyle, DatumStyle;
        public bool Top = true, Datum = true, Rebuild = true, Sources = true, TopBreakline = true, DatumBreakline = true;
        public string[] TopCodes = [], DatumCodes = [];
        public Size Size;
        public bool Saved;
    }

    private static readonly Dictionary<CorridorSurfaceMode, Settings> Last = new()
    {
        [CorridorSurfaceMode.Configured] = new(), [CorridorSurfaceMode.QuickSingle] = new()
    };
    private bool _restoring = true;
    private readonly ObjectId _databaseIdentity = A.Db.BlockTableId;
    public CorridorSurfaceMode Mode { get; private set; }

    /// <summary>Changes modes without leaking configurable values into quick execution.</summary>
    private void ChangeMode()
    {
        if (_restoring) return;
        SaveCurrentSettings();
        Mode = (CorridorSurfaceMode)_modeSelector.SelectedIndex;
        RestoreLastSettings();
    }

    /// <summary>Captures selections and all editable configuration independently for each mode.</summary>
    private void SaveCurrentSettings()
    {
        var state = Last[Mode];
        state.DatabaseIdentity = _databaseIdentity;
        state.Corridors = CorridorIds.ToArray();
        state.TopStyle = (cmbTopSurfaceStyle.SelectedItem as StyleItem)?.StyleId ?? ObjectId.Null;
        state.DatumStyle = (cmbDatumSurfaceStyle.SelectedItem as StyleItem)?.StyleId ?? ObjectId.Null;
        state.Top = chkCreateTopSurface.Checked;
        state.Datum = chkCreateDatumSurface.Checked;
        state.Rebuild = chkRebuildCorridor.Checked;
        state.Sources = chkAddToSectionSources.Checked;
        state.TopBreakline = chkTopAddAsBreakline.Checked;
        state.DatumBreakline = chkDatumAddAsBreakline.Checked;
        state.TopCodes = chkListTopLinkCodes.CheckedItems.Cast<object>().Select(x => x.ToString()!).ToArray();
        state.DatumCodes = chkListDatumLinkCodes.CheckedItems.Cast<object>().Select(x => x.ToString()!).ToArray();
        state.Size = PersistentState.CaptureFormSize(this, state.Size);
        state.Saved = true;
    }

    /// <summary>Restores per-mode settings after loading drawing-backed choices.</summary>
    private void RestoreLastSettings()
    {
        _restoring = true;
        try
        {
            var state = Last[Mode];
            bool quick = Mode == CorridorSurfaceMode.QuickSingle;
            lstCorridors.ClearSelected();
            lstCorridors.SelectionMode = quick ? SelectionMode.One : SelectionMode.MultiExtended;
            bool sameDrawing = state.Saved && state.DatabaseIdentity == _databaseIdentity;
            if (sameDrawing)
            {
                var alive = PersistentState.FilterAlive(state.Corridors, A.Db);
                if (alive.Count != state.Corridors.Length) alive.Clear();
                for (int i = 0; i < lstCorridors.Items.Count; i++)
                    if (alive.Contains(((CorridorItem)lstCorridors.Items[i]).CorridorId)) lstCorridors.SetSelected(i, true);
            }
            if (!sameDrawing && !quick) LoadStyles();
            UpdateSelectedCorridors();
            if (CorridorIds.Count > 0) LoadLinkCodesFromCorridors();
            else LoadDefaultLinkCodes();
            chkCreateTopSurface.Checked = quick || state.Top;
            chkCreateDatumSurface.Checked = quick || state.Datum;
            chkRebuildCorridor.Checked = quick || state.Rebuild;
            chkAddToSectionSources.Checked = quick || state.Sources;
            chkTopAddAsBreakline.Checked = quick || state.TopBreakline;
            chkDatumAddAsBreakline.Checked = quick || state.DatumBreakline;
            if (sameDrawing && !quick)
            {
                RestoreStyle(cmbTopSurfaceStyle, state.TopStyle);
                RestoreStyle(cmbDatumSurfaceStyle, state.DatumStyle);
                RestoreCodes(chkListTopLinkCodes, state.TopCodes);
                RestoreCodes(chkListDatumLinkCodes, state.DatumCodes);
            }
            groupBoxCorridorSurface.Visible = !quick;
            groupBoxLinkCodes.Visible = !quick;
            groupBoxOptions.Visible = !quick;
            btnSelectAllCorridors.Enabled = !quick;
            _quickDescription.Visible = quick;
            PersistentState.RestoreFormSize(this, state.Size);
        }
        finally { _restoring = false; }
    }

    /// <summary>Restores a style only if it still appears in the current drawing list.</summary>
    private static void RestoreStyle(ComboBox combo, ObjectId id)
    {
        combo.SelectedIndex = 0;
        foreach (StyleItem item in combo.Items)
            if (item.StyleId == id && (id.IsNull || PersistentState.IsAlive(id, A.Db))) { combo.SelectedItem = item; break; }
    }

    /// <summary>Reapplies exact checked codes; absent codes are not replaced by defaults.</summary>
    private static void RestoreCodes(CheckedListBox list, string[] codes)
    {
        for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, codes.Contains(list.Items[i].ToString()));
    }

    /// <summary>Rejects stale/cross-drawing selections before any creation transaction.</summary>
    public bool ValidateSelection()
    {
        try
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null || doc.Database.BlockTableId != _databaseIdentity
                || !CorridorSurfaceQuickPreset.AcceptsCount(Mode, CorridorIds.Count)
                || CorridorIds.Any(id => !PersistentState.IsAlive(id, doc.Database)))
                throw new InvalidOperationException("Hãy chọn lại Corridor hợp lệ; chế độ nhanh chỉ chọn một.");
            using var tr = doc.Database.TransactionManager.StartTransaction();
            foreach (var id in CorridorIds)
                if (tr.GetObject(id, OpenMode.ForRead) is not Autodesk.Civil.DatabaseServices.Corridor)
                    throw new InvalidOperationException("Đối tượng được chọn không phải Corridor.");
            if (Mode == CorridorSurfaceMode.Configured)
                foreach (var combo in new[] { cmbTopSurfaceStyle, cmbDatumSurfaceStyle })
                    if (combo.SelectedItem is not StyleItem style ||
                        (!style.StyleId.IsNull && !PersistentState.IsAlive(style.StyleId, doc.Database)))
                        throw new InvalidOperationException("Style không còn hợp lệ. Hãy chọn lại.");
            tr.Commit();
            return true;
        }
        catch (System.Exception ex)
        {
            MessageBox.Show(ex.Message, "Kiểm tra lựa chọn");
            return false;
        }
    }
}