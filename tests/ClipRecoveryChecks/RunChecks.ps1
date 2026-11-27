# Run with: pwsh -NoProfile -File tests/ClipRecoveryChecks/RunChecks.ps1
# Tests production method bodies with simulated CAD objects; never attaches to AutoCAD.
param([string]$SourcePath = '', [string]$OutputDirectory = '')
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if ([string]::IsNullOrWhiteSpace($SourcePath)) {
    $SourcePath = Join-Path $repoRoot 'MyFirstProject/Acad Tool/34.AT_Clip3dSolid.cs'
}
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $checkoutName = Split-Path $repoRoot -Leaf
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ("CadClipRecoveryChecks/" + $checkoutName)
}
$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText($SourcePath)
$methods = foreach ($name in @('ProcessSolidIds','ProcessSurfaceIds','IsValidSolid','GetSurfaceArea','ClipSolidOutside')) {
    $match = [regex]::Match($source, '(?ms)^        private static [^\r\n]*\b' + $name + '\([^\r\n]*.*?^        }')
    if (!$match.Success) { throw "Missing method: $name" }
    $match.Value
}
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$project = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>disable</Nullable><NoWarn>CS0649</NoWarn></PropertyGroup></Project>'
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'ClipRecoveryProbe.csproj'), $project)
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'Extracted.cs'), "using System; using System.Collections.Generic; public static partial class Probe {" + [Environment]::NewLine + ($methods -join [Environment]::NewLine) + [Environment]::NewLine + "}")
$harness = @'
using System;
using System.Collections.Generic;

// The methods under test are extracted unchanged from the production source.
// CAD boundary objects are test doubles. This does not run the Autodesk kernel.
public static partial class Probe
{
    private static int checks;
    private static bool booleanFailed;
    private static bool emptyResult;
    private static double remainingVolume = 5;
    private static void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
    private static void Reject(Action action, string message)
    {
        checks++;
        try { action(); } catch (InvalidOperationException) { return; }
        throw new Exception(message);
    }
    public static void Main()
    {
        var tr = new Transaction();
        var ids = new List<ObjectId> { new(1) };
        var cutters = new List<CutterInfo> { new() };
        var form = new Clip3dSolidForm { DeleteOriginal = true };
        var spaces = new Dictionary<ObjectId, BlockTableRecord>();
        var unlocked = new HashSet<ObjectId>();
        var stats = new ClipStatistics();
        var ed = new Editor();
        var solid = new Solid3d { Volume = 10 };
        tr.Value = solid;
        booleanFailed = true;
        Reject(() => ProcessSolidIds(ids, cutters, form, tr, ed, spaces, unlocked, stats),
            "Partial boolean failure must abort instead of deleting the source solid");
        Check(!solid.IsErased, "Failed solid source was erased");
        var surface = new AcDbSurface { Area = 10 };
        tr.Value = surface;
        Reject(() => ProcessSurfaceIds(ids, cutters, form, tr, ed, spaces, unlocked, stats),
            "Partial boolean failure must abort instead of deleting the source surface");
        Check(!surface.IsErased, "Failed surface source was erased");
        booleanFailed = false;
        tr.Value = solid;
        ProcessSolidIds(ids, cutters, form, tr, ed, spaces, unlocked, stats);
        Check(solid.IsErased && stats.ErasedOriginalSolid == 1, "Successful clipping must retain normal delete behavior");
        solid = new Solid3d { Volume = 10 };
        tr.Value = solid;
        form.DeleteOriginal = false;
        ProcessSolidIds(ids, cutters, form, tr, ed, spaces, unlocked, stats);
        Check(!solid.IsErased, "Keep source option must remain respected");
        foreach (double volume in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
            Reject(() => IsValidSolid(new Solid3d { Volume = volume }), "Unverifiable solid volume must be rejected");
        Check(IsValidSolid(new Solid3d { Volume = 1e-10 }), "Small positive solid must not be classified empty");
        Check(!IsValidSolid(new Solid3d { IsNull = true }), "Successful null ACIS result is empty");
        Reject(() => IsValidSolid(null), "Missing wrapper is not proof of empty geometry");
        Reject(() => IsValidSolid(new Solid3d { IsDisposed = true }), "Disposed wrapper is not proof of empty geometry");
        Reject(() => IsValidSolid(new Solid3d { IsErased = true }), "Erased wrapper is not proof of empty geometry");
        foreach (double area in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
            Reject(() => GetSurfaceArea(new AcDbSurface { Area = area }), "Unverifiable area must not trigger deletion");
        Check(GetSurfaceArea(new AcDbSurface { Area = 3 }) == 3, "Valid surface measurement changed");
        form.DeleteOriginal = true;
        bool failed = false;
        var space = new BlockTableRecord();
        stats = new ClipStatistics();
        emptyResult = true;
        ClipSolidOutside(solid, solid, cutters, form, space, tr, ed, stats, out bool erase, out bool inside, ref failed);
        Check(erase && inside && !failed, "Successful empty subtraction must remove the source when requested");
        booleanFailed = true;
        failed = false;
        ClipSolidOutside(solid, solid, cutters, form, space, tr, ed, stats, out erase, out inside, ref failed);
        Check(!erase && !inside && failed, "Failed empty result must never prove complete removal");
        booleanFailed = false;
        emptyResult = false;
        failed = false;
        remainingVolume = 5;
        ClipSolidOutside(solid, solid, cutters, form, space, tr, ed, stats, out erase, out inside, ref failed);
        Check(erase && !inside && stats.CreatedSolidOutside == 1, "Valid partial subtraction must produce a result");
        remainingVolume = 10;
        ClipSolidOutside(solid, solid, cutters, form, space, tr, ed, stats, out erase, out inside, ref failed);
        Check(!erase && stats.UnaffectedCount == 1, "Unaffected solid must remain unchanged");
        Console.WriteLine($"PASS: {checks} production-method regression checks using simulated CAD objects; no live CAD.");
    }
    private readonly record struct ObjectId(int Value);
    private enum OpenMode { ForRead, ForWrite }
    private class Entity
    {
        public string Handle = "TEST";
        public ObjectId BlockId = new(2);
        public bool IsErased;
    }
    private class Solid3d : Entity
    {
        public bool IsNull, IsDisposed, RecordHistory;
        public double Volume;
        public object Clone() => MemberwiseClone();
        public Extents3d GeometricExtents => new();
    }
    private class AcDbSurface : Entity { public double Area; public double GetArea() => Area; }
    private class Extents3d { public Point MinPoint => new(); public Point MaxPoint => new(); }
    private class Point { public double DistanceTo(Point other) => 1; }
    private class CutterInfo { }
    private class Clip3dSolidForm { public bool DeleteOriginal, AssignLayer; public string LayerOutside = "0"; }
    private class BlockTableRecord { }
    private class Editor { public void WriteMessage(string message) { } }
    private class Transaction { public Entity Value; public Entity GetObject(ObjectId id, OpenMode mode) => Value; }
    private class ClipStatistics
    {
        public int FailedCount, UnaffectedCount, ErasedOriginalSolid, ErasedOriginalSurface;
        public int CompletelyInsideErased, CreatedSolidOutside;
    }
    private static List<CutterInfo> GetIntersectingCutters(Entity source, List<CutterInfo> cutters) => cutters;
    private static BlockTableRecord GetSpace(Transaction tr, ObjectId id, Dictionary<ObjectId, BlockTableRecord> cache) => new();
    private static void ClipSolidEntity(Solid3d source, Entity properties, List<CutterInfo> cutters,
        Clip3dSolidForm form, BlockTableRecord space, Transaction tr, Editor ed, ClipStatistics stats,
        out bool erase, out bool inside, out bool fail) { erase = true; inside = false; fail = booleanFailed; }
    private static void ClipSurfaceEntity(AcDbSurface source, Entity properties, List<CutterInfo> cutters,
        Clip3dSolidForm form, BlockTableRecord space, Transaction tr, Editor ed, ClipStatistics stats,
        out bool erase, out bool inside, out bool fail) { erase = true; inside = false; fail = booleanFailed; }
    private static void EraseOriginalEntity(Entity source, Transaction tr, HashSet<ObjectId> unlocked) => source.IsErased = true;
    private static double GetSolidVolume(Solid3d solid) => solid.Volume;
    private static void SubtractCuttersFromSolid(ref Solid3d target, List<CutterInfo> cutters,
        BlockTableRecord space, Transaction tr, Editor ed, ref bool failed)
    { target.IsNull = emptyResult; target.Volume = remainingVolume; failed = booleanFailed; }
    private static void AppendResultEntity(Entity result, Entity source, bool assign, string layer,
        BlockTableRecord space, Transaction tr) { }
    private static void DisposeOrEraseSolid(Solid3d solid) { solid.IsDisposed = true; }
    private static bool CheckIfSolidIntersectsCutters(Solid3d source, List<CutterInfo> cutters,
        BlockTableRecord space, Transaction tr) => true;
}
'@
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'Program.cs'), $harness)
$dotnetExe = if (Test-Path "$env:USERPROFILE/.dotnet/dotnet.exe") { "$env:USERPROFILE/.dotnet/dotnet.exe" } else { 'dotnet' }
& $dotnetExe run --project (Join-Path $OutputDirectory 'ClipRecoveryProbe.csproj') -c Debug
exit $LASTEXITCODE
