using MyFirstProject.Shared.Geometry;

internal static class AssemblyChecks
{
    private const double Tol = 1e-6;
    private static readonly AssemblySideSpec Standard = new(3.5, -.02, 1, -.05, 2d / 3, 1);
    private static readonly AssemblySideSpec Wider = new(4.25, -.03, 1.5, -.04, .5, .9);

    public static void Run()
    {
        var symmetric = new AssemblyRequirements(Standard, Standard);
        var both = Road(Standard, Standard);
        var asymmetric = Road(Standard, Wider);
        var good = Check(both, symmetric);
        Require(good.Count(f => f.Code == "ShapeArea") == 6, "Thiếu sáu diện tích vùng kín");
        Require(good.Count(f => f.Code == "ZeroExpansion") == 4, "Thiếu giải thích hai mở rộng mỗi bên");
        Clean(good);
        Clean(Check(asymmetric, new(Standard, Wider)));
        Has(Check(asymmetric, symmetric), "Parameter", "R0");
        Has(Check(asymmetric, symmetric), "Parameter", "R2");
        Clean(Check(both));

        // P0 và P1 cùng P_Ranh: gắn nhầm P0 vẫn khớp tọa độ nếu dịch cả taluy theo.
        foreach (int i in new[] { 2, 5 })
        {
            var slope = both.Parts[i];
            var edge = both.Parts[i - 1];
            var shifted = slope.Points.Select(p => p with { X = p.X - slope.X + edge.X, Y = p.Y - slope.Y + edge.Y }).ToArray();
            var wrong = Replace(both, i, slope with { Hook = 0, X = edge.X, Y = edge.Y, Points = shifted });
            Has(Check(wrong, symmetric), "OuterHook", slope.Key);
            Has(Check(Replace(both, i, slope with { Y = slope.Y + .01 })), "HookPosition", slope.Key);
        }
        var lane = both.Parts[0];
        AssemblyFinding[] WithParam(string key, double value) => Check(Replace(both, 0, lane with
            { Parameters = new Dictionary<string, double>(lane.Parameters) { [key] = value } }));
        Clean(WithParam("Vertical", double.PositiveInfinity));
        Has(WithParam("Vertical", double.NaN), "Parameter", lane.Key);
        Has(WithParam("B_MD", double.PositiveInfinity), "Parameter", lane.Key);
        Has(Check(Replace(both, 0, lane with { ParentKey = "L2", Hook = 2 })), "ParentCycle", lane.Key);
        Has(Check(Replace(both, 0, lane with { Status = "OutOfDate" })), "Status", lane.Key);
        Has(Check(Replace(both, 0, lane with { Side = 1 }), symmetric), "Side", lane.Key);
        Has(Check(Replace(both, 0, lane with { Points = [lane.Points[0], lane.Points[0]] })), "Point", lane.Key);
        Has(Check(Replace(both, 0, lane with { Points = lane.Points.Select(p => p.Index == 1 ? p with { Y = -.5 } : p).ToArray() })), "Geometry", lane.Key);
        Has(Check(both with { Parts = both.Parts[..5] }, symmetric), "Composition");
        Has(Check(both with { GroupCount = 1 }, symmetric), "Groups");
        Has(Check(both with { Parts = [] }), "Empty");
        var unknown = lane with { Parameters = new Dictionary<string, double>(), IsComposer = false };
        Has(Check(Replace(both, 0, unknown)), "Unmapped", lane.Key);
        Has(Check(Replace(both, 0, unknown), symmetric), "Unmapped", lane.Key);
        CheckWidening(both, lane);
        CheckShapes(both, lane);
        // Sai số nhỏ từng thành phần nhưng vượt dung sai tại mép lề thực.
        var shiftedSpec = Standard with { LaneWidth = 3.5 + .75 * Tol, ShoulderWidth = 1 + .75 * Tol };
        Has(Check(Road(shiftedSpec, Standard), symmetric), "ExtentMismatch", "L1");
        Has(Check(both with { Units = "Feet" }, symmetric), "Units");
        Has(Check(Replace(both, 0, lane with { Embedded = false }), symmetric), "Embedded", lane.Key);
        var shortEdge = both.Parts[1];
        var bent = shortEdge with { Points = [.. shortEdge.Points, new(2, -4, -.5, [])], Links = [new(0, [0,2,1], [])] };
        Has(Check(Replace(both, 1, bent), symmetric), "SurfaceLink", shortEdge.Key);
        var toe = both.Parts[2];
        var shiftedHead = toe with { Points = [toe.Points[0], toe.Points[1] with { Y = toe.Y - .2 }, toe.Points[2]] };
        Has(Check(Replace(both, 2, shiftedHead)), "Origin", toe.Key);
        var crossing = lane with { Points = lane.Points.Select(p => p.Index == 2 ? p with { X = .4 } : p).ToArray() };
        Has(Check(Replace(both, 0, crossing)), "Crossing", lane.Key);
        var missing = lane with { Shapes = [lane.Shapes[0], lane.Shapes[1], lane.Shapes[0] with { Index = 2 }] };
        Has(Check(Replace(both, 0, missing)), "DuplicateShape", lane.Key);
        try { AssemblyAudit.Check(both, symmetric, double.NaN); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidOperationException("Chấp nhận dung sai NaN");
    }

    private static void CheckWidening(AssemblySnapshot road, AssemblyPart lane)
    {
        var changed = new Dictionary<string, double>(lane.Parameters) { ["B2_MR"] = .01 };
        var findings = Check(Replace(road, 0, lane with { Parameters = changed }));
        Has(findings, "ZeroLink", lane.Key);
        Require(findings.Count(f => f.Key == lane.Key && f.Code == "ZeroExpansion") == 1,
            "Không được lấy B3_MR=0 hoặc B_ViaHe=0 giải thích cho B2_MR");
        changed.Remove("B2_MR");
        Has(Check(Replace(road, 0, lane with { Parameters = changed })), "ZeroLink", lane.Key);
        var extra = new AssemblyLink(40, [1, 1], []);
        Has(Check(Replace(road, 0, lane with { Links = [.. lane.Links, extra] })), "ZeroLink", lane.Key);
    }

    private static void CheckShapes(AssemblySnapshot road, AssemblyPart lane)
    {
        var open = lane.Shapes[0] with { Links = [0, 1, 3] };
        Has(Check(Replace(road, 0, lane with { Shapes = [open] })), "OpenShape", lane.Key);
        var flat = lane.Points.Select(p => p with { Y = 0 }).ToArray();
        Has(Check(Replace(road, 0, lane with { Points = flat })), "ZeroArea", lane.Key);
        var invalid = lane.Shapes[0] with { Links = [0, 1, 3, 99] };
        Has(Check(Replace(road, 0, lane with { Shapes = [invalid] })), "OpenShape", lane.Key);
        var disjoint = lane.Shapes[0] with { Links = [0, 1, 2, 3, 7, 8, 9, 10, 11] };
        Has(Check(Replace(road, 0, lane with { Shapes = [disjoint] })), "OpenShape", lane.Key);
    }

    private static AssemblySnapshot Road(AssemblySideSpec left, AssemblySideSpec right) =>
        new("Thử", [.. Side(-1, "L", left), .. Side(1, "R", right)], 2, Units: "Meters");

    private static AssemblyPart[] Side(int side, string key, AssemblySideSpec s)
    {
        double w = side * s.LaneWidth, y = s.LaneWidth * s.LaneSlope;
        double x2 = w + side * s.ShoulderWidth, y2 = y + s.ShoulderWidth * s.ShoulderSlope;
        int[][] edges = [[0,1],[1,2],[0,3],[2,3],[2,4],[3,5],[4,6],[5,6],[6,7],[5,8],[7,9],[8,9]];
        var lane = new AssemblyPart(key+"0", "A", key, side, null, null, 0, 0,
            [new(0,0,0,["P_Tim"]),new(1,w,y,["P_MD"]),new(2,w,y-.05,[]),new(3,0,-.05,[]),new(4,w,y-.05,[]),
             new(5,0,-.12,[]),new(6,w,y-.12,[]),new(7,w,y-.12,[]),new(8,0,-.30,[]),new(9,w,y-.30,[])],
            edges.Select((e,i) => new AssemblyLink(i,e,[])).ToArray(),
            [new(0,[0,1,3,2],["S1"]),new(1,[3,5,7,6,4],["S2"]),new(2,[7,8,10,11,9],["S3"])],
            new Dictionary<string,double> { ["B_MD"] = s.LaneWidth, ["DocMatDuong"] = s.LaneSlope, ["B_ViaHe"] = 0,
                ["B2_MR"] = 0, ["B3_MR"] = 0, ["N1"] = 3 }, true, "UpToDate", true);
        var shoulder = new AssemblyPart(key+"1", "B", key, side, lane.Key, 1, w, y,
            [new(0,w,y,["P_Ranh"]),new(1,x2,y2,["P_Ranh","Ledat"])], [new(0,[0,1],[])], [],
            new Dictionary<string,double> { ["B_Le"] = s.ShoulderWidth, ["I_Le"] = s.ShoulderSlope }, true, "UpToDate", true);
        var slope = new AssemblyPart(key+"2", "C", key, side, shoulder.Key, 1, x2, y2,
            [new(0,x2,y2,["P_DinhTaluy"]),new(1,x2,y2,["P_DinhTaluy"]),new(2,x2+side*5,y2-5*s.FillSlope,["P_ChanTLDap"])],
            [new(0,[1,2],[])], [], new Dictionary<string,double> { ["DocTaluyDap"] = s.FillSlope, ["DocTaluyDao"] = s.CutSlope },
            true, "UpToDate", true);
        return [lane, shoulder, slope];
    }

    private static AssemblySnapshot Replace(AssemblySnapshot road, int index, AssemblyPart part) =>
        road with { Parts = road.Parts.Select((p, i) => i == index ? part : p).ToArray() };

    private static AssemblyFinding[] Check(AssemblySnapshot s, AssemblyRequirements? r = null) =>
        AssemblyAudit.Check(s, r ?? new(), Tol);

    private static void Clean(AssemblyFinding[] findings) => Require(findings.All(f => f.Level == AssemblyLevel.Info),
        string.Join("; ", findings.Where(f => f.Level != AssemblyLevel.Info).Select(f => f.Message)));

    private static void Has(AssemblyFinding[] findings, string code, string? key = null) =>
        Require(findings.Any(f => f.Code == code && (key == null || f.Key == key) && f.Level != AssemblyLevel.Info),
            $"Không phát hiện {code} tại {key}");

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
