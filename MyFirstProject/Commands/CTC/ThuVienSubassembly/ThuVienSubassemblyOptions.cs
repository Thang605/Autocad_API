using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.CTC.ThuVienSubassembly;

public sealed class ThuVienSubassemblyOptions
{
    public string Root { get; set; } = "";
    public string Search { get; set; } = "";
    public string Units { get; set; } = "Metric";
    public string EntryKey { get; set; } = "";
    public int SelectedTab { get; set; }
    public ObjectId DrawingObjectId { get; set; } = ObjectId.Null;
    public ObjectId TargetAssemblyId { get; set; } = ObjectId.Null;
    public string ImportName { get; set; } = "";
    public bool AttachToAssembly { get; set; }
}
