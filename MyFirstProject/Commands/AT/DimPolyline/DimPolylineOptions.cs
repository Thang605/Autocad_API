using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.DimPolyline;

internal sealed class DimPolylineOptions : QuickDraftOptions
{
    public double Gap { get; set; } = 7;
    public int Side { get; set; } = 0;
}
