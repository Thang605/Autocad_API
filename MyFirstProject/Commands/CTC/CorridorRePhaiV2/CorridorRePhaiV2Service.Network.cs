using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;

namespace MyFirstProject.Commands.CTC.CorridorRePhaiV2;

// Adapter for a pre-resolved corner. The caller owns the outer network transaction.
internal static partial class CorridorRePhaiV2Service
{
    internal sealed record Tie(Alignment Line, Profile Grade, double Station, double Offset,
        double JoinStation, double Boundary, double Slope);

    internal static IEnumerable<(string Key, Bend Arc)> SelectedArcs(Transaction tr, ObjectId[] ids)
    {
        foreach (var item in ReadCurbs(tr, ids, null))
            yield return (item.Key, item.Arc ?? throw new InvalidOperationException($"Cung {item.Key}: {item.Error}"));
    }

    internal static void AppendTurn(Database db, Transaction tr, CivilDocument civil, Corridor road,
        CorridorRePhaiV2Options options, string key, Bend arc, Tie first, Tie last, XY q, ObjectId edge)
    {
        Leg Resolve(Tie t)
        {
            double Z(double s) => TurnRules.CurbZ(Elevation(t.Grade, s), t.Offset, t.Slope);
            return new(t.Line, t.Grade, t.Station, t.Offset, t.JoinStation, Z(t.Station),
                Math.Abs(t.Boundary - t.Station), Z(t.Boundary));
        }
        var input = new Input(db, tr, civil, road, [], [], [], options);
        double z = TurnRules.JoinZ(Elevation(first.Grade, first.JoinStation), Elevation(last.Grade, last.JoinStation));
        Apply(input, new Plan(key, arc, Resolve(first), Resolve(last), q, z, edge, null));
    }
}
