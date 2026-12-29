using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.UI;
using WinFormsComboBox = System.Windows.Forms.ComboBox;

namespace MyFirstProject.Commands.CTC.CorridorRePhaiV2;

internal sealed partial class CorridorRePhaiV2Form
{
    // Tách trạng thái theo DWG, không giữ bản vẽ đã đóng sống suốt phiên Civil 3D.
    private static readonly ConditionalWeakTable<Database, DrawingSettings> LastByDrawing = new();
    private readonly DrawingSettings _settings;
    private readonly HashSet<string> _checkedKeys = new(StringComparer.Ordinal);

    private sealed class DrawingSettings
    {
        public CorridorRePhaiV2Options? Last;
        public Size FormSize;
        public string[] Keys = [];
    }

    private static ObjectId SelectedId(WinFormsComboBox combo) =>
        combo.SelectedItem is Choice choice ? choice.Id : ObjectId.Null;

    private CorridorRePhaiV2Options ReadOptionsFromControls() => new(
        SelectedId(_corridor), SelectedId(_assembly), SelectedId(_surface),
        _curbs, _edges, _profiles.CheckedItems.Cast<Choice>().Select(c => c.Id).ToArray(),
        (double)_maxOffset.Value, (double)_maxSidewalk.Value, (double)_crossSlope.Value, _update.Checked,
        _widthTarget.Text.Trim(), _elevationTarget.Text.Trim(), _edgeTarget.Text.Trim());

    private void FillChoices(WinFormsComboBox combo, Choice[] choices, ObjectId previous, bool optional = false)
    {
        if (optional) combo.Items.Add(new Choice(ObjectId.Null, "— Không dùng —"));
        combo.Items.AddRange(choices);
        if (PersistentState.IsAlive(previous, _db) && choices.FirstOrDefault(c => c.Id == previous) is { } saved)
            combo.SelectedItem = saved;
        else if (optional || choices.Length == 1 && previous.IsNull)
            combo.SelectedIndex = 0;
    }

    private void RestoreLastSettings(Catalog catalog)
    {
        var last = _settings.Last;
        PersistentState.RestoreFormSize(this, _settings.FormSize.IsEmpty ? new Size(960, 750) : _settings.FormSize);
        FillChoices(_corridor, catalog.Corridors, last?.CorridorId ?? ObjectId.Null);
        FillChoices(_assembly, catalog.Assemblies, last?.AssemblyId ?? ObjectId.Null);
        FillChoices(_surface, catalog.Surfaces, last?.SurfaceId ?? ObjectId.Null, optional: true);
        _curbs = PersistentState.FilterAlive(last?.Curbs, _db).ToArray();
        _edges = PersistentState.FilterAlive(last?.Edges, _db).ToArray();
        RefreshSelection();
        var preferred = PersistentState.FilterAlive(last?.Profiles, _db).ToHashSet();
        foreach (var profile in catalog.Profiles)
            _profiles.Items.Add(profile, preferred.Contains(profile.Id));
        if (last == null) return;

        PersistentState.SetValueSafe(_maxOffset, (decimal)last.MaxOffset);
        PersistentState.SetValueSafe(_maxSidewalk, (decimal)last.MaxSidewalk);
        PersistentState.SetValueSafe(_crossSlope, (decimal)last.CrossSlope);
        _update.Checked = last.AllowUpdate;
        _widthTarget.Text = last.WidthTarget;
        _elevationTarget.Text = last.ElevationTarget;
        _edgeTarget.Text = last.EdgeTarget;
        // Chỉ tích lại khóa hợp lệ sau khi người dùng chạy xem trước mới.
        _checkedKeys.UnionWith(_settings.Keys);
    }

    private void SaveCurrentSettings()
    {
        try
        {
            _settings.Last = ReadOptionsFromControls();
            _settings.FormSize = PersistentState.CaptureFormSize(this, _settings.FormSize);
            _settings.Keys = _checkedKeys.ToArray();
        }
        catch (Exception ex)
        {
            Warn($"Không lưu được thiết lập cho lần sau.\n{ex.Message}");
        }
    }
}
