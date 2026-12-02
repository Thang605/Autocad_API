using System;
using System.Collections.Generic;
using System.Diagnostics;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Commands.AT.Gop3DSolid.Core;

using CadColor = Autodesk.AutoCAD.Colors.Color;

namespace MyFirstProject.Commands.AT.Gop3DSolid
{
    internal static partial class Gop3DSolidService
    {
        private enum MergePassKind
        {
            Touching = 0,
            Disjoint = 1,
            Recovery = 2
        }

        internal sealed class MergeWorkNode
        {
            public int NodeId;
            public Solid3d Solid;
            public SolidBounds3D LocalBounds;
            public double Weight;
            public double InputVolume;
            public ObjectId PrimarySourceId;
            public double PrimarySourceVolume;
            public string PrimaryLayerName;
            public CadColor PrimaryColor;
            public List<ObjectId> AbsorbedSourceIds;
            public bool WasOriginalSolid;

            public MergeWorkNode(
                int nodeId,
                Solid3d solid,
                SolidBounds3D localBounds,
                double weight,
                double inputVolume,
                ObjectId primarySourceId,
                double primarySourceVolume,
                string primaryLayerName,
                CadColor primaryColor,
                List<ObjectId> absorbedSourceIds,
                bool wasOriginalSolid)
            {
                NodeId = nodeId;
                Solid = solid;
                LocalBounds = localBounds;
                Weight = weight;
                InputVolume = inputVolume;
                PrimarySourceId = primarySourceId;
                PrimarySourceVolume = primarySourceVolume;
                PrimaryLayerName = primaryLayerName;
                PrimaryColor = primaryColor;
                AbsorbedSourceIds = absorbedSourceIds;
                WasOriginalSolid = wasOriginalSolid;
            }
        }

        private static bool IsUserCancelled()
        {
            try
            {
                return HostApplicationServices.Current?.UserBreak() == true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsTimeLimitExceeded(Stopwatch globalSw, int maxMergeSeconds)
        {
            return maxMergeSeconds > 0 && globalSw.Elapsed.TotalSeconds >= maxMergeSeconds;
        }

        private static List<MergeWorkNode> MergeGroup(
            string groupName,
            List<MergeWorkNode> nodes,
            Gop3DSolidOptions options,
            Stopwatch globalSw,
            List<string> warnings,
            ref int nextNodeId,
            ref bool cancelledByUser,
            ref bool timeLimitReached,
            ProgressMeter? progress,
            out Gop3DSolidGroupSummary summary)
        {
            Stopwatch groupSw = Stopwatch.StartNew();
            int inputCount = nodes.Count;
            double inputVol = SumInputVolumes(nodes);

            if (nodes.Count <= 1)
            {
                double outVol = nodes.Count == 1 ? SafeGetVolume(nodes[0].Solid) : 0.0;
                groupSw.Stop();
                summary = new Gop3DSolidGroupSummary
                {
                    GroupName = groupName,
                    InputCount = inputCount,
                    OutputCount = nodes.Count,
                    InputVolume = inputVol,
                    OutputVolume = outVol,
                    ElapsedSeconds = groupSw.Elapsed.TotalSeconds
                };
                return nodes;
            }

            ShiftVector3D groupShift = options.ShiftToLocalOrigin
                ? ComputeAndApplyGroupShift(nodes)
                : default;

            int touchingMerges = 0;
            int disjointMerges = 0;
            int fallbackMerges = 0;
            int failedPairsCount = 0;

            bool requireSingleBody = options.GroupingMode == SolidMergeGroupingMode.AdjacentOnly;
            var failedPhasePairs = new HashSet<(int, int)>();

            // Pha 1: Ghép cây nhị phân các khối chạm / chồng AABB
            nodes = RunMergeRounds(
                nodes,
                MergePassKind.Touching,
                requireSingleBody,
                options.TouchTolerance,
                groupShift,
                options.MaxMergeSeconds,
                globalSw,
                failedPhasePairs,
                ref nextNodeId,
                ref touchingMerges,
                ref failedPairsCount,
                ref cancelledByUser,
                ref timeLimitReached,
                progress);

            if (!requireSingleBody && nodes.Count > 1 && !cancelledByUser && !timeLimitReached)
            {
                // Pha 2: Ghép nhanh O(1) các khối hoàn toàn rời nhau (Multi-Lump ACIS)
                double gapTol = Math.Max(0.01, options.TouchTolerance);
                nodes = RunMergeRounds(
                    nodes,
                    MergePassKind.Disjoint,
                    requireSingleBody: false,
                    gapTol,
                    groupShift,
                    options.MaxMergeSeconds,
                    globalSw,
                    failedPhasePairs,
                    ref nextNodeId,
                    ref disjointMerges,
                    ref failedPairsCount,
                    ref cancelledByUser,
                    ref timeLimitReached,
                    progress);
            }

            if (!requireSingleBody && nodes.Count > 1 && !cancelledByUser && !timeLimitReached)
            {
                // Pha 3: Phục hồi 3 tầng và hợp nhất phần dư (dịch tâm cặp / CleanBody / WCS)
                var failedRecoveryPairs = new HashSet<(int, int)>();
                nodes = RunMergeRounds(
                    nodes,
                    MergePassKind.Recovery,
                    requireSingleBody: false,
                    options.TouchTolerance,
                    groupShift,
                    options.MaxMergeSeconds,
                    globalSw,
                    failedRecoveryPairs,
                    ref nextNodeId,
                    ref fallbackMerges,
                    ref failedPairsCount,
                    ref cancelledByUser,
                    ref timeLimitReached,
                    progress);
            }

            if (!groupShift.IsZero)
            {
                ShiftNodes(nodes, new ShiftVector3D(-groupShift.X, -groupShift.Y, -groupShift.Z));
            }

            if (!requireSingleBody && nodes.Count > 1 && !cancelledByUser && !timeLimitReached)
            {
                string handles = FormatRepresentativeHandles(nodes, 10);
                warnings.Add(
                    $"Nhóm '{groupName}' còn {nodes.Count} khối chưa hợp nhất được thành 1 khối duy nhất (đã bảo toàn toàn bộ thể tích). " +
                    $"Handle đại diện: {handles}.");
            }

            double finalVol = SumActualVolumes(nodes);
            groupSw.Stop();
            summary = new Gop3DSolidGroupSummary
            {
                GroupName = groupName,
                InputCount = inputCount,
                OutputCount = nodes.Count,
                InputVolume = inputVol,
                OutputVolume = finalVol,
                TouchingMerges = touchingMerges,
                DisjointMerges = disjointMerges,
                FallbackMerges = fallbackMerges,
                FailedPairs = failedPairsCount,
                ElapsedSeconds = groupSw.Elapsed.TotalSeconds
            };
            return nodes;
        }

        private static List<MergeWorkNode> RunMergeRounds(
            List<MergeWorkNode> nodes,
            MergePassKind passKind,
            bool requireSingleBody,
            double tolerance,
            ShiftVector3D groupShift,
            int maxMergeSeconds,
            Stopwatch globalSw,
            HashSet<(int, int)> failedPairs,
            ref int nextNodeId,
            ref int successCounter,
            ref int failCounter,
            ref bool cancelledByUser,
            ref bool timeLimitReached,
            ProgressMeter? progress)
        {
            bool allowRecovery = passKind == MergePassKind.Recovery;
            int maxRounds = passKind == MergePassKind.Recovery ? 32 : 64;

            for (int round = 0; round < maxRounds && nodes.Count > 1; round++)
            {
                if (IsUserCancelled()) { cancelledByUser = true; break; }
                if (IsTimeLimitExceeded(globalSw, maxMergeSeconds)) { timeLimitReached = true; break; }

                List<MergePairCandidate> pairs = SelectRoundPairs(nodes, passKind, tolerance, failedPairs);
                if (pairs.Count == 0) break;

                var used = new bool[nodes.Count];
                var nextRound = new List<MergeWorkNode>(nodes.Count);
                bool anyMerged = false;

                for (int i = 0; i < pairs.Count; i++)
                {
                    if (IsUserCancelled()) { cancelledByUser = true; break; }
                    if (IsTimeLimitExceeded(globalSw, maxMergeSeconds)) { timeLimitReached = true; break; }

                    MergePairCandidate c = pairs[i];
                    used[c.IndexA] = true;
                    used[c.IndexB] = true;

                    MergeWorkNode a = nodes[c.IndexA];
                    MergeWorkNode b = nodes[c.IndexB];

                    if (TryUnionPairSafe(a, b, requireSingleBody, groupShift, allowRecovery, ref nextNodeId, out MergeWorkNode? merged))
                    {
                        nextRound.Add(merged!);
                        successCounter++;
                        anyMerged = true;
                    }
                    else
                    {
                        failedPairs.Add(SolidUnionPlanner.PairKey(a.NodeId, b.NodeId));
                        failCounter++;
                        nextRound.Add(a);
                        nextRound.Add(b);
                    }
                    progress?.MeterProgress();
                }

                for (int i = 0; i < nodes.Count; i++)
                {
                    if (!used[i]) nextRound.Add(nodes[i]);
                }

                nodes = nextRound;
                if (cancelledByUser || timeLimitReached || !anyMerged) break;
            }

            return nodes;
        }

        private static List<MergePairCandidate> SelectRoundPairs(
            List<MergeWorkNode> nodes,
            MergePassKind passKind,
            double tolerance,
            HashSet<(int, int)> failedPairs)
        {
            var bounds = new SolidBounds3D[nodes.Count];
            var weights = new double[nodes.Count];
            var nodeIds = new int[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
            {
                bounds[i] = nodes[i].LocalBounds;
                weights[i] = nodes[i].Weight;
                nodeIds[i] = nodes[i].NodeId;
            }

            return passKind switch
            {
                MergePassKind.Touching => SolidUnionPlanner.FindTouchingMatching(bounds, weights, nodeIds, failedPairs, tolerance),
                MergePassKind.Disjoint => SolidUnionPlanner.FindDisjointMatching(bounds, weights, nodeIds, failedPairs, tolerance),
                _ => SolidUnionPlanner.FindFallbackMatching(bounds, weights, nodeIds, failedPairs)
            };
        }

        private static bool TryUnionPairSafe(
            MergeWorkNode a,
            MergeWorkNode b,
            bool requireSingleBody,
            ShiftVector3D groupShift,
            bool allowRecovery,
            ref int nextNodeId,
            out MergeWorkNode? merged)
        {
            merged = null;
            Solid3d? resultSolid = null;

            if (!allowRecovery)
            {
                resultSolid = TryBooleanUniteClone(a.Solid, b.Solid, default, cleanFirst: false, requireSingleBody);
            }
            else
            {
                ShiftVector3D pairShift = SolidUnionPlanner.ComputePairShift(a.LocalBounds, b.LocalBounds);
                if (!pairShift.IsZero)
                {
                    resultSolid = TryBooleanUniteClone(a.Solid, b.Solid, pairShift, cleanFirst: false, requireSingleBody);
                }
                if (resultSolid == null)
                {
                    resultSolid = TryBooleanUniteClone(a.Solid, b.Solid, pairShift, cleanFirst: true, requireSingleBody);
                }
                if (resultSolid == null && !groupShift.IsZero)
                {
                    var toWcs = new ShiftVector3D(-groupShift.X, -groupShift.Y, -groupShift.Z);
                    resultSolid = TryBooleanUniteClone(a.Solid, b.Solid, toWcs, cleanFirst: false, requireSingleBody);
                }
                if (resultSolid == null && pairShift.IsZero && groupShift.IsZero)
                {
                    resultSolid = TryBooleanUniteClone(a.Solid, b.Solid, default, cleanFirst: false, requireSingleBody);
                }
            }

            if (resultSolid == null) return false;

            bool keepA = a.PrimarySourceVolume >= b.PrimarySourceVolume;
            var absorbed = new List<ObjectId>(a.AbsorbedSourceIds.Count + b.AbsorbedSourceIds.Count);
            absorbed.AddRange(a.AbsorbedSourceIds);
            absorbed.AddRange(b.AbsorbedSourceIds);

            merged = new MergeWorkNode(
                nextNodeId++,
                resultSolid,
                SafeGetBounds(resultSolid),
                a.Weight + b.Weight,
                a.InputVolume + b.InputVolume,
                keepA ? a.PrimarySourceId : b.PrimarySourceId,
                keepA ? a.PrimarySourceVolume : b.PrimarySourceVolume,
                keepA ? a.PrimaryLayerName : b.PrimaryLayerName,
                keepA ? a.PrimaryColor : b.PrimaryColor,
                absorbed,
                wasOriginalSolid: false);

            SafeDispose(a.Solid);
            SafeDispose(b.Solid);
            return true;
        }

        private static Solid3d? TryBooleanUniteClone(
            Solid3d sourceA,
            Solid3d sourceB,
            ShiftVector3D tempShift,
            bool cleanFirst,
            bool requireSingleBody)
        {
            Solid3d? aWork = null;
            Solid3d? bWork = null;
            bool returned = false;
            try
            {
                aWork = sourceA.Clone() as Solid3d;
                bWork = sourceB.Clone() as Solid3d;
                if (aWork == null || bWork == null) return null;

                aWork.RecordHistory = false;
                bWork.RecordHistory = false;

                if (cleanFirst)
                {
                    try { aWork.CleanBody(); } catch { }
                    try { bWork.CleanBody(); } catch { }
                }

                if (!tempShift.IsZero)
                {
                    Matrix3d forward = Matrix3d.Displacement(new Vector3d(tempShift.X, tempShift.Y, tempShift.Z));
                    aWork.TransformBy(forward);
                    bWork.TransformBy(forward);
                }

                aWork.BooleanOperation(BooleanOperationType.BoolUnite, bWork);
                if (aWork.IsNull) return null;

                double vol = SafeGetVolume(aWork);
                if (!double.IsFinite(vol) || vol <= 1e-10) return null;

                if (requireSingleBody)
                {
                    Solid3d[]? extras = aWork.SeparateBody();
                    if (extras != null && extras.Length > 0)
                    {
                        for (int i = 0; i < extras.Length; i++) SafeDispose(extras[i]);
                        return null;
                    }
                }

                if (!tempShift.IsZero)
                {
                    aWork.TransformBy(Matrix3d.Displacement(new Vector3d(-tempShift.X, -tempShift.Y, -tempShift.Z)));
                }

                returned = true;
                return aWork;
            }
            catch
            {
                return null;
            }
            finally
            {
                SafeDispose(bWork);
                if (!returned) SafeDispose(aWork);
            }
        }

        private static ShiftVector3D ComputeAndApplyGroupShift(List<MergeWorkNode> nodes)
        {
            var bounds = new SolidBounds3D[nodes.Count];
            for (int i = 0; i < nodes.Count; i++) bounds[i] = nodes[i].LocalBounds;

            ShiftVector3D shift = SolidUnionPlanner.ComputeGroupShift(bounds);
            if (!shift.IsZero) ShiftNodes(nodes, shift);
            return shift;
        }

        private static void ShiftNodes(List<MergeWorkNode> nodes, ShiftVector3D shift)
        {
            Matrix3d mat = Matrix3d.Displacement(new Vector3d(shift.X, shift.Y, shift.Z));
            for (int i = 0; i < nodes.Count; i++)
            {
                try
                {
                    nodes[i].Solid.TransformBy(mat);
                    nodes[i].LocalBounds = SafeGetBounds(nodes[i].Solid);
                }
                catch { }
            }
        }
    }
}
