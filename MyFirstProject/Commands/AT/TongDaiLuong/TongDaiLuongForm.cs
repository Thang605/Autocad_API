using Autodesk.AutoCAD.ApplicationServices;
using MyFirstProject.Shared.UI;
using System.Windows.Forms;

namespace MyFirstProject.Commands.AT.TongDaiLuong;

/// <summary>One modal input surface with independently remembered calculation presets.</summary>
public sealed partial class TongDaiLuongForm : CadSelectionForm
{
    private readonly ComboBox _preset;

    /// <summary>Restores the last mode before attaching change handlers.</summary>
    public TongDaiLuongForm(Document document) : this(document, CreatePresetSelector()) { }

    /// <summary>Supplies the initialized selector to the shared selection surface.</summary>
    private TongDaiLuongForm(Document document, ComboBox selector)
        : base(document, "Tổng đại lượng", Description(Current(selector)), SourcePrompt(Current(selector)),
            Current(selector).SourceFilter, Destination(Current(selector)), DestinationPrompt(Current(selector)),
            States[selector.SelectedIndex], selector)
    {
        _preset = selector;
        RestoreLastSettings();
        _preset.SelectedIndexChanged += (_, _) => ChangePreset();
        FormClosing += (_, _) => SaveCurrentSettings();
    }

    public TongDaiLuongOptions Options => new()
    {
        Preset = Current(_preset), SourceIds = SelectedIds, TargetId = TargetId, Point = SelectedPoint
    };

    /// <summary>Switches configuration without opening another form or reusing another mode's inputs.</summary>
    private void ChangePreset()
    {
        var preset = Current(_preset);
        ConfigureSelection(Description(preset), SourcePrompt(preset), preset.SourceFilter,
            Destination(preset), DestinationPrompt(preset), States[_preset.SelectedIndex]);
    }
}