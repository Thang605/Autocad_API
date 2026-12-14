# Run with: pwsh -NoProfile -File tests/ClipRecoveryChecks/RunChecks.ps1
# Tests production method bodies with simulated CAD objects; never attaches to AutoCAD.
param([string]$SourcePath = '', [string]$OutputDirectory = '')
$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $checkoutName = Split-Path $repoRoot -Leaf
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ("CadClipRecoveryChecks/" + $checkoutName)
}
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($SourcePath)) {
    $acadToolDir = Join-Path $repoRoot 'MyFirstProject/Acad Tool'
    $sourceFiles = Get-ChildItem -LiteralPath $acadToolDir -Filter '34.AT_Clip3dSolid*.cs' -File | Sort-Object Name
    if ($sourceFiles.Count -eq 0) { throw "Missing source files matching 34.AT_Clip3dSolid*.cs in $acadToolDir" }
    $source = ($sourceFiles | ForEach-Object { [IO.File]::ReadAllText($_.FullName) }) -join [Environment]::NewLine
}
else {
    $source = [IO.File]::ReadAllText($SourcePath)
}
$methodNames = @(
    'ProcessSolidIds',
    'ProcessSurfaceIds',
    'IsValidSolid',
    'TryGetSurfaceArea',
    'GetSurfaceArea',
    'IsValidSurface',
    'ClipSolidOutside',
    'ClipSurfaceOutside',
    'SubtractCuttersFromSurface',
    'RollbackCreatedEntities'
)
$methods = foreach ($name in $methodNames) {
    $match = [regex]::Match($source, '(?ms)^        private static [^\r\n]*\b' + $name + '\([^\r\n]*.*?^        }')
    if (!$match.Success) { throw "Missing method: $name" }
    $match.Value
}
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$project = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>disable</Nullable><NoWarn>CS0649</NoWarn></PropertyGroup></Project>'
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'ClipRecoveryProbe.csproj'), $project)
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'Extracted.cs'), "using System; using System.Collections.Generic; using Autodesk.AutoCAD.Runtime; using Exception = System.Exception; public static partial class Probe {" + [Environment]::NewLine + ($methods -join [Environment]::NewLine) + [Environment]::NewLine + "}")
$harness = @'
using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Runtime;

namespace Autodesk.AutoCAD.Runtime
{
    public enum ErrorStatus { OK = 0, GeneralModelingFailure = 1 }
    public class Exception : System.Exception
    {
        public ErrorStatus ErrorStatus { get; }
        public Exception(ErrorStatus status, string msg) : base(msg) => ErrorStatus = status;
    }
}

// The methods under test are extracted unchanged from the production source.
// CAD boundary objects are test doubles. This does not run the Autodesk kernel.
public static partial class Probe
{
    private static int checks;
    private static bool booleanFailed;
    private static bool emptyResult;
    private static double remainingVolume = 5;

    private static bool surfSubtractReturnsNull = true;
    private static bool surfSubtractThrows;
    private static bool surfIntersects = true;
    private static double surfRemainingArea = 5;
    private static bool throwOnFirstEntity;
    private static int nextObjectId = 100;

    private static void Check(bool value, string message) { checks++; if (!value) throw new System.Exception(message); }
    private static void Reject(Action action, string message)
    {
        checks++;
        try { action(); } catch (InvalidOperationException) { return; }
        throw new System.Exception(message);
    }

    public static void Main()
    {
        var tr = new Transaction();
        var cutters = new List<CutterInfo> { new() { Solid = new Solid3d() } };
        var form = new Clip3dSolidForm { DeleteOriginal = true };
        var spaces = new Dictionary<ObjectId, BlockTableRecord>();
        var unlocked = new HashSet<ObjectId>();
        var ed = new Editor();

        // 1. Per-entity isolation for Solids: failing first solid rolls back its partial outputs, keeps source, and still processes second solid
        var sFail = new Solid3d { Handle = "S1", Volume = 10 };
        var sOk = new Solid3d { Handle = "S2", Volume = 10 };
        tr.Objects[new(1)] = sFail;
        tr.Objects[new(2)] = sOk;
        var stats = new ClipStatistics();
        throwOnFirstEntity = true;
        ProcessSolidIds(new List<ObjectId> { new(1), new(2) }, cutters, form, tr, ed, spaces, unlocked, stats);
        Check(!sFail.IsErased, "Failed solid source must remain untouched");
        Check(sOk.IsErased && stats.ErasedOriginalSolid == 1, "Second valid solid must still be clipped when first solid fails");
        Check(stats.FailedCount == 1 && stats.FailedHandles.Contains("S1"), "Failed solid handle must be recorded");
        Check(stats.CreatedSolidOutside == 1, "Partial output from failed solid must be rolled back from stats");
        Check(tr.AppendedPartialOnFail != null && tr.AppendedPartialOnFail.IsErased, "Partial DB output of failed solid must be erased");
        throwOnFirstEntity = false;

        // 2. Per-entity isolation for Surfaces: failing first surface does not block second surface
        var fFail = new AcDbSurface { Handle = "F1", Area = 10 };
        var fOk = new AcDbSurface { Handle = "F2", Area = 10 };
        tr.Objects[new(3)] = fFail;
        tr.Objects[new(4)] = fOk;
        stats = new ClipStatistics();
        throwOnFirstEntity = true;
        ProcessSurfaceIds(new List<ObjectId> { new(3), new(4) }, cutters, form, tr, ed, spaces, unlocked, stats);
        Check(!fFail.IsErased, "Failed surface source must remain untouched");
        Check(fOk.IsErased && stats.ErasedOriginalSurface == 1, "Second valid surface must still be clipped when first fails");
        Check(stats.FailedCount == 1 && stats.FailedHandles.Contains("F1"), "Failed surface handle must be recorded");
        throwOnFirstEntity = false;

        // 3. SubtractCuttersFromSurface returning null (AutoCAD in-place modification success) with positive remaining area
        surfSubtractReturnsNull = true;
        surfSubtractThrows = false;
        surfRemainingArea = 6;
        bool failed = false;
        var space = new BlockTableRecord();
        var surf = new AcDbSurface { Handle = "F3", Area = 10 };
        stats = new ClipStatistics();
        ClipSurfaceOutside(surf, surf, cutters, form, space, tr, ed, stats, out bool erase, out bool inside, ref failed);
        Check(!failed && erase && !inside && stats.CreatedSurfaceOutside == 1,
            "Surface.BooleanSubtract returning null on in-place success must succeed");

        // 4. Surface completely inside cutter: BooleanSubtract returns null and remaining area is 0
        surfRemainingArea = 0;
        surfIntersects = true;
        failed = false;
        stats = new ClipStatistics();
        ClipSurfaceOutside(surf, surf, cutters, form, space, tr, ed, stats, out erase, out inside, ref failed);
        Check(!failed && erase && inside,
            "Surface completely inside cutter (0 remaining area) must erase source cleanly without throwing");

        // 5. Failed surface subtraction must never delete source even when area is 0
        surfSubtractThrows = true;
        surfRemainingArea = 0;
        failed = false;
        stats = new ClipStatistics();
        ClipSurfaceOutside(surf, surf, cutters, form, space, tr, ed, stats, out erase, out inside, ref failed);
        Check(failed && !erase && !inside,
            "Failed surface subtraction must never delete source");
        surfSubtractThrows = false;

        // 6. Keep source option respected on normal Solid processing
        var solidKeep = new Solid3d { Handle = "S3", Volume = 10 };
        tr.Objects[new(5)] = solidKeep;
        form.DeleteOriginal = false;
        booleanFailed = false;
        stats = new ClipStatistics();
        ProcessSolidIds(new List<ObjectId> { new(5) }, cutters, form, tr, ed, spaces, unlocked, stats);
        Check(!solidKeep.IsErased, "Keep source option must remain respected");

        // 7. IsValidSolid & GetSurfaceArea invariants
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

        // 8. ClipSolidOutside invariants
        form.DeleteOriginal = true;
        failed = false;
        stats = new ClipStatistics();
        emptyResult = true;
        var solid = new Solid3d { Handle = "S4", Volume = 10 };
        ClipSolidOutside(solid, solid, cutters, form, space, tr, ed, stats, out erase, out inside, ref failed);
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

    private readonly record struct ObjectId(int Value)
    {
        public bool IsNull => Value == 0;
    }
    private enum OpenMode { ForRead, ForWrite }
    private class Entity : IDisposable
    {
        public ObjectId ObjectId = new(0);
        public string Handle = "TEST";
        public ObjectId BlockId = new(2);
        public bool IsErased;
        public bool IsDisposed;
        public virtual void Erase(bool erasing) => IsErased = erasing;
        public virtual void Dispose() => IsDisposed = true;
    }
    private class Solid3d : Entity
    {
        public bool IsNull, RecordHistory;
        public double Volume;
        public object Clone() => MemberwiseClone();
        public Extents3d GeometricExtents => new();
        public void TransformBy(Matrix3d m) { }
    }
    private class AcDbSurface : Entity
    {
        public double Area;
        public double GetArea() => Area;
        public Extents3d GeometricExtents => new();
        public object Clone() => MemberwiseClone();
        public void TransformBy(Matrix3d m) { }
        public AcDbSurface BooleanSubtract(Solid3d cutter)
        {
            if (surfSubtractThrows)
                throw new Autodesk.AutoCAD.Runtime.Exception(ErrorStatus.GeneralModelingFailure, "Simulated ASM failure");
            Area = surfRemainingArea;
            if (surfSubtractReturnsNull) return null;
            return new AcDbSurface { Area = surfRemainingArea };
        }
    }
    private struct Vector3d
    {
        public double X, Y, Z;
        public Vector3d(double x, double y, double z) { X = x; Y = y; Z = z; }
        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public static Vector3d operator +(Vector3d a, Vector3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vector3d operator -(Vector3d a) => new(-a.X, -a.Y, -a.Z);
    }
    private struct Matrix3d
    {
        public static Matrix3d Displacement(Vector3d v) => new();
    }
    private class Extents3d { public Point MinPoint => new(); public Point MaxPoint => new(); }
    private class Point
    {
        public double X => 0;
        public double Y => 0;
        public double Z => 0;
        public double DistanceTo(Point other) => 1;
    }
    private class CutterInfo { public Solid3d Solid = new(); }
    private class Clip3dSolidForm { public bool DeleteOriginal, AssignLayer; public string LayerOutside = "0"; }
    private class BlockTableRecord { }
    private class Editor { public void WriteMessage(string message) { } }
    private class Transaction
    {
        public readonly Dictionary<ObjectId, Entity> Objects = new();
        public Entity AppendedPartialOnFail;
        public Entity GetObject(ObjectId id, OpenMode mode) => Objects[id];
    }
    private class ClipStatistics
    {
        public int FailedCount, UnaffectedCount, ErasedOriginalSolid, ErasedOriginalSurface;
        public int CompletelyInsideErased, CreatedSolidInside, CreatedSolidOutside;
        public int CreatedSurfaceInside, CreatedSurfaceOutside;
        public readonly List<string> FailedHandles = new();
    }
    private static List<CutterInfo> GetIntersectingCutters(Entity source, List<CutterInfo> cutters) => cutters;
    private static BlockTableRecord GetSpace(Transaction tr, ObjectId id, Dictionary<ObjectId, BlockTableRecord> cache) => new();
    private static void ClipSolidEntity(Solid3d source, Entity properties, List<CutterInfo> cutters,
        Clip3dSolidForm form, BlockTableRecord space, Transaction tr, Editor ed, ClipStatistics stats,
        out bool erase, out bool inside, out bool fail, List<Entity> createdEntities = null)
    {
        if (throwOnFirstEntity && source.Handle == "S1")
        {
            var partial = new Solid3d { ObjectId = new(nextObjectId++) };
            createdEntities?.Add(partial);
            tr.AppendedPartialOnFail = partial;
            stats.CreatedSolidOutside++;
            erase = false; inside = false; fail = true;
            return;
        }
        stats.CreatedSolidOutside++;
        erase = true; inside = false; fail = booleanFailed;
    }
    private static void ClipSurfaceEntity(AcDbSurface source, Entity properties, List<CutterInfo> cutters,
        Clip3dSolidForm form, BlockTableRecord space, Transaction tr, Editor ed, ClipStatistics stats,
        out bool erase, out bool inside, out bool fail, List<Entity> createdEntities = null)
    {
        if (throwOnFirstEntity && source.Handle == "F1")
        {
            var partial = new AcDbSurface { ObjectId = new(nextObjectId++) };
            createdEntities?.Add(partial);
            stats.CreatedSurfaceOutside++;
            erase = false; inside = false; fail = true;
            return;
        }
        stats.CreatedSurfaceOutside++;
        erase = true; inside = false; fail = booleanFailed;
    }
    private static void EraseOriginalEntity(Entity source, Transaction tr, HashSet<ObjectId> unlocked) => source.IsErased = true;
    private static double GetSolidVolume(Solid3d solid) => solid.Volume;
    private static Vector3d GetOriginShift3d(Entity primary, Entity secondary) => new(0, 0, 0);
    private static void SubtractCuttersFromSolid(ref Solid3d target, List<CutterInfo> cutters,
        BlockTableRecord space, Transaction tr, Editor ed, ref bool failed)
    { target.IsNull = emptyResult; target.Volume = remainingVolume; failed = booleanFailed; }
    private static void AppendResultEntity(Entity result, Entity source, bool assign, string layer,
        BlockTableRecord space, Transaction tr, List<Entity> createdTracker = null)
    {
        result.ObjectId = new(nextObjectId++);
        createdTracker?.Add(result);
    }
    private static void DisposeOrEraseSolid(Solid3d solid) { solid.IsDisposed = true; }
    private static bool CheckIfSurfaceIntersectsCutters(AcDbSurface source, List<CutterInfo> cutters) => surfIntersects;
}
'@
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'Program.cs'), $harness)
$dotnetExe = if (Test-Path "$env:USERPROFILE/.dotnet/dotnet.exe") { "$env:USERPROFILE/.dotnet/dotnet.exe" } else { 'dotnet' }
& $dotnetExe run --project (Join-Path $OutputDirectory 'ClipRecoveryProbe.csproj') -c Debug
exit $LASTEXITCODE
