using System.Windows.Forms;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.TongDaiLuong;

public sealed partial class TongDaiLuongForm
{
    /// <summary>Builds a bounded list of legacy behaviors, not arbitrary untested combinations.</summary>
    private static ComboBox CreatePresetSelector()
    {
        var selector = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList,
            DisplayMember = nameof(TongDaiLuongPreset.Label), AccessibleName = "Chế độ tổng đại lượng" };
        foreach (var preset in TongDaiLuongPreset.All) selector.Items.Add(preset);
        selector.SelectedIndex = _lastPreset >= 0 && _lastPreset < selector.Items.Count ? _lastPreset : 0;
        return selector;
    }

    /// <summary>Reads the selected immutable calculation descriptor.</summary>
    private static TongDaiLuongPreset Current(ComboBox selector) => (TongDaiLuongPreset)selector.SelectedItem!;

    /// <summary>Describes side effects as well as the measured property.</summary>
    private static string Description(TongDaiLuongPreset preset) => preset.Label + ". " +
        (preset.CreateText ? "Tạo Text trên layer TinhTong, cao 2, kiểu Standard. " : "Chọn Text/MText đích. ") +
        (preset.AddExisting ? "Giữ nguyên nội dung cũ làm đầu biểu thức cộng. " : "") +
        "Nguồn phải hỗ trợ thuộc tính " + preset.Property + ".";

    /// <summary>Provides a prompt matching the actual field property.</summary>
    private static string SourcePrompt(TongDaiLuongPreset preset) => "\nChọn nguồn tính tổng " + preset.Property + ": ";

    /// <summary>Maps the preset to the shared input destination.</summary>
    private static CadSelectionDestination Destination(TongDaiLuongPreset preset) =>
        preset.CreateText ? CadSelectionDestination.Point : CadSelectionDestination.Text;

    /// <summary>Requests only the destination needed by this mode.</summary>
    private static string DestinationPrompt(TongDaiLuongPreset preset) =>
        preset.CreateText ? "\nChọn vị trí đặt Text: " : "\nChọn Text/MText đích: ";
}