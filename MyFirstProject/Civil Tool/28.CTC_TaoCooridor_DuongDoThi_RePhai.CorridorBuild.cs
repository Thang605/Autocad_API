using System;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Civil_Tool;
using MyFirstProject.Extensions;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;

namespace Civil3DCsharp
{
    partial class CTC_TaoCooridor_DuongDoThi_RePhai_Commands
    {
        private static ExecutionResult ProcessSinglePairWithSharedConfig(
            Transaction tr,
            AlignmentPolylinePair pair,
            CorridorObjects objects,
            int pairIndex,
            ObjectIdCollection sharedAlignmentTargets,
            ObjectIdCollection sharedProfileTargets,
            ObjectIdCollection sharedSurfaceTargets,
            TargetMappingConfiguration targetMapping)
        {
            try
            {
                var alignment = tr.GetObject(pair.AlignmentId, OpenMode.ForRead) as Alignment;
                var polyline = tr.GetObject(pair.PolylineId, OpenMode.ForRead) as Polyline;

                if (alignment == null)
                {
                    return new ExecutionResult { Success = false, Message = "Không thể lấy đối tượng alignment" };
                }

                if (polyline == null)
                {
                    return new ExecutionResult { Success = false, Message = "Không thể lấy đối tượng polyline" };
                }

                A.Ed.WriteMessage($"\nAlignment: {alignment.Name}");
                A.Ed.WriteMessage($"Polyline: {pair.PolylineName}");

                // Validate alignment has profile
                if (alignment.GetProfileIds().Count == 0)
                {
                    return new ExecutionResult
                    {
                        Success = false,
                        Message = $"Alignment '{alignment.Name}' không có profile"
                    };
                }

                // Call the corridor creation method with shared configuration
                try
                {
                    A.Ed.WriteMessage($"\n→ Tạo corridor với cấu hình đã thiết lập...");

                    TaoCooridorDuongDoThiWithSharedConfig(
                        alignment,
                        objects.Corridor,
                        polyline,
                        objects.AssemblyId,
                        objects.AssemblyName,
                        sharedAlignmentTargets,
                        sharedProfileTargets,
                        sharedSurfaceTargets,
                        targetMapping);

                    A.Ed.WriteMessage($"\n{SUCCESS_INDICATOR} Đã thiết lập targets cho subassemblies");
                    return new ExecutionResult { Success = true };
                }
                catch (System.Exception ex)
                {
                    return new ExecutionResult
                    {
                        Success = false,
                        Message = $"Lỗi khi tạo corridor: {ex.Message}"
                    };
                }
            }
            catch (System.Exception ex)
            {
                return new ExecutionResult
                {
                    Success = false,
                    Message = $"Lỗi khi xử lý cặp: {ex.Message}"
                };
            }
        }

        // ========== MOVED METHODS FROM UtilitiesC3D ==========

        private static (double Start, double End) GetTurnRegionStations(Alignment alignment)
        {
            if (alignment.Entities.Count == 0)
                throw new InvalidOperationException($"Alignment '{alignment.Name}' không có hình học.");

            // Preserve the original convention: the second entity is the turn.
            // A single-entity alignment uses that entity's complete station range.
            var entity = alignment.Entities.GetEntityByOrder(alignment.Entities.Count > 1 ? 1 : 0);
            var range = entity switch
            {
                AlignmentLine line => (Start: line.StartStation, End: line.EndStation),
                AlignmentArc arc => (Start: arc.StartStation, End: arc.EndStation),
                AlignmentSpiral spiral => (Start: spiral.StartStation, End: spiral.EndStation),
                _ => throw new InvalidOperationException($"Chưa hỗ trợ đoạn rẽ kiểu {entity.EntityType}.")
            };
            if (!double.IsFinite(range.Start) || !double.IsFinite(range.End) || range.End <= range.Start)
                throw new InvalidOperationException($"Phạm vi lý trình không hợp lệ: {alignment.Name}.");
            return range;
        }

        public static void TaoCooridorDuongDoThiWithSharedConfig(
            Alignment alignment,
            Corridor corridor,
            Polyline polyline,
            ObjectId assemblyId,
            string assemblyName,
            ObjectIdCollection sharedAlignmentTargets,
            ObjectIdCollection sharedProfileTargets,
            ObjectIdCollection sharedSurfaceTargets,
            TargetMappingConfiguration targetMapping)
        {
            // start transaction
            using Transaction tr = A.Db.TransactionManager.StartTransaction();
            try
            {
                Corridor corridorWrite = tr.GetObject(corridor.Id, OpenMode.ForWrite) as Corridor ?? corridor;

                //get station from alignment
                var (startStation, endStation) = GetTurnRegionStations(alignment);

                // set start and end point for corridor region
                var profileIds = alignment.GetProfileIds();
                if (profileIds.Count == 0)
                {
                    throw new InvalidOperationException($"Alignment '{alignment.Name}' không có profile.");
                }
                ObjectId profileId = profileIds[0];
                Profile? profile = tr.GetObject(profileId, OpenMode.ForRead) as Profile;
                if (profile == null || startStation < profile.StartingStation || endStation > profile.EndingStation)
                    throw new InvalidOperationException($"Profile không phủ hết đoạn rẽ của alignment '{alignment.Name}'.");

                //check baseline exist
                string baselineName = "BL-" + alignment.Name + "-" + profile?.Name;
                foreach (Baseline BL in corridorWrite.Baselines)
                {
                    if (BL.Name == baselineName)
                    {
                        corridorWrite.Baselines.Remove(corridorWrite.Baselines[baselineName]);
                        break;
                    }
                }

                // then add it again
                Baseline baselineAdd = corridorWrite.Baselines.Add("BL-" + alignment.Name + "-" + profile?.Name, alignment.Id, profileId);

                // Use the provided assembly
                A.Ed.WriteMessage($"\nSử dụng assembly: {assemblyName}");

                string regionName = "RG-" + alignment.Name + "-" + startStation.ToString("F2") + "-" + endStation.ToString("F2");
                BaselineRegion baselineRegion = baselineAdd.BaselineRegions.Add(regionName, assemblyId, startStation, endStation);

                //set frequency for assembly
                SetFrequencySection(baselineRegion, 2);

                // Prepare target collections (with THIS corridor's polyline)
                ObjectIdCollection TagetIds_0 = sharedAlignmentTargets;
                ObjectIdCollection TagetIds_1 = sharedProfileTargets;
                ObjectIdCollection TagetIds_2 = sharedSurfaceTargets;
                ObjectIdCollection TagetIds_3 = new ObjectIdCollection { polyline.Id };

                //get target for subassembly
                SubassemblyTargetInfoCollection subassemblyTargetInfoCollection = baselineRegion.GetTargets();

                A.Ed.WriteMessage($"\nSố lượng subassembly targets: {subassemblyTargetInfoCollection.Count}");

                // Check if we have any targets available
                bool hasAnyTargets = (TagetIds_0.Count > 0) || (TagetIds_1.Count > 0) || (TagetIds_2.Count > 0) || (TagetIds_3.Count > 0);

                if (!hasAnyTargets)
                {
                    A.Ed.WriteMessage("\n‼ CẢNH BÁO: Không có target objects nào để gắn kết!");
                    A.Ed.WriteMessage($"\nℹ️ Đã tạo corridor region '{regionName}' không có targets.");
                    tr.Commit();
                    return;
                }

                // Apply target configuration based on mapping
                // First check for SavedConnections (primitives, survives across transactions)
                if (targetMapping.UseFormConfig && targetMapping.SavedConnections != null && targetMapping.SavedConnections.Count > 0)
                {
                    A.Ed.WriteMessage("\n=== Áp dụng cấu hình từ Form/Saved Config ===");
                    ApplyTargetConfigurationFromSaved(baselineRegion, targetMapping.SavedConnections,
                        TagetIds_0, TagetIds_1, TagetIds_2, TagetIds_3);
                }
                else if (targetMapping.UseFormConfig && targetMapping.TargetConnections != null && targetMapping.TargetConnections.Count > 0)
                {
                    A.Ed.WriteMessage("\n=== Áp dụng cấu hình từ Form (đã lưu) ===");
                    ApplyTargetConfigurationFromForm(baselineRegion, targetMapping.TargetConnections,
                        TagetIds_0, TagetIds_1, TagetIds_2, TagetIds_3);
                }
                else
                {
                    A.Ed.WriteMessage("\n=== Áp dụng cấu hình Target mặc định ===");
                    ApplySimpleAndReliableTargetConfiguration(baselineRegion, TagetIds_0, TagetIds_1, TagetIds_2, TagetIds_3);
                }

                // Verification step
                var finalTargetCollection = baselineRegion.GetTargets();
                int configuredTargets = 0;
                for (int i = 0; i < finalTargetCollection.Count; i++)
                {
                    var targetInfo = finalTargetCollection[i];
                    if (targetInfo.TargetIds.Count > 0)
                    {
                        configuredTargets++;
                    }
                }

                A.Ed.WriteMessage($"\n✅ Đã tạo corridor region '{regionName}' với {configuredTargets}/{finalTargetCollection.Count} targets được cấu hình.");
                tr.Commit();
            }
            catch (Autodesk.AutoCAD.Runtime.Exception e)
            {
                A.Ed.WriteMessage($"\nLỗi AutoCAD: {e.Message}");
                tr.Abort();
                throw;
            }
            catch (System.Exception generalEx)
            {
                A.Ed.WriteMessage($"\nLỗi: {generalEx.Message}");
                tr.Abort();
                throw;
            }
        }

        [Obsolete("Use TaoCooridorDuongDoThiWithSharedConfig instead for better performance")]
        public static void TaoCooridorDuongDoThiWithAssembly(Alignment alignment, Corridor corridor, Alignment alignment1, Alignment alignment2, Polyline polyline, ObjectId assemblyId, string assemblyName)
        {
            // start transantion
            using Transaction tr = A.Db.TransactionManager.StartTransaction();
            try
            {
                UserInput UI = new();
                UtilitiesCAD CAD = new();

                //start here

                //get station from alignment
                double[] station = new double[alignment.Entities.Count];
                for (int i = 0; i < alignment.Entities.Count; i++)
                {
                    AlignmentEntity alignmentEntity = alignment.Entities.GetEntityByOrder(i);
                    switch (alignmentEntity.EntityType)
                    {
                        case AlignmentEntityType.Line:
                            {
                                AlignmentLine? alignmentLine = alignmentEntity as AlignmentLine;
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                                station[i] = alignmentLine.Length;
#pragma warning restore CS8602 // Dereference of apossibly null reference.
                                break;
                            }
                        case AlignmentEntityType.Arc:
                            {
                                AlignmentArc? alignmentArc = alignmentEntity as AlignmentArc;
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                                station[i] = alignmentArc.Length;
#pragma warning restore CS8602 // Dereference of apossibly null reference.
                                break;
                            }
                    }
                }
                double startStation = station[0];
                double endStation = station[0] + station[1];

                // set start and end point for corridor region
                if (alignment.GetProfileIds().Count == 0)
                {
                    A.Ed.WriteMessage($"\nLỗi: Alignment '{alignment.Name}' không có profile. Vui lòng tạo profile trước khi tạo corridor.");
                    return;
                }
                ObjectId profileId = alignment.GetProfileIds()[0];
                Profile? profile = tr.GetObject(profileId, OpenMode.ForRead) as Profile;

                Corridor corridorWrite = tr.GetObject(corridor.Id, OpenMode.ForWrite) as Corridor ?? corridor;

                //check baseline exist
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                string baselineName = "BL-" + alignment.Name + "-" + profile.Name;
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                foreach (Baseline BL in corridorWrite.Baselines)
                {
                    if (BL.Name == baselineName)
                    {
                        corridorWrite.Baselines.Remove(corridorWrite.Baselines[baselineName]);
                        break;
                    }
                }

                // then add it again
                Baseline baselineAdd = corridorWrite.Baselines.Add("BL-" + alignment.Name + "-" + profile.Name, alignment.Id, profileId);

                // Use the provided assembly
                A.Ed.WriteMessage($"\nSử dụng assembly: {assemblyName}");

                string regionName = "RG-" + alignment.Name + "-" + startStation.ToString("F2") + "-" + endStation.ToString("F2");
                BaselineRegion baselineRegion = baselineAdd.BaselineRegions.Add(regionName, assemblyId, startStation, endStation);

                //set frequency for assembly
                SetFrequencySection(baselineRegion, 2);

                // Verify target alignments have profiles
                if (alignment1.GetProfileIds().Count == 0)
                {
                    A.Ed.WriteMessage($"\nCảnh báo: Target alignment 1 '{alignment1.Name}' không có profile.");
                }
                if (alignment2.GetProfileIds().Count == 0)
                {
                    A.Ed.WriteMessage($"\nCảnh báo: Target alignment 2 '{alignment2.Name}' không có profile.");
                }

                ObjectId profileId_1 = alignment1.GetProfileIds().Count > 0 ? alignment1.GetProfileIds()[0] : ObjectId.Null;
                ObjectId profileId_2 = alignment2.GetProfileIds().Count > 0 ? alignment2.GetProfileIds()[0] : ObjectId.Null;

                // set target 0 - alignments
                ObjectIdCollection TagetIds_0 = [alignment1.Id, alignment2.Id];

                // set target 1 - profiles
                ObjectIdCollection TagetIds_1 = [];
                if (profileId_1 != ObjectId.Null) TagetIds_1.Add(profileId_1);
                if (profileId_2 != ObjectId.Null) TagetIds_1.Add(profileId_2);

                // set target 2 - surfaces (simplified implementation - just get available surfaces)
                ObjectIdCollection TagetIds_2 = [];
                try
                {
                    A.Ed.WriteMessage("\nTự động tìm kiếm surfaces có sẵn...");

                    // Get surfaces in model space
                    ObjectId surfaceId = UserInput.GSurfaceId("Chọn surface để target taluy");
                    if (surfaceId != ObjectId.Null)
                    {
                        TagetIds_2.Add(surfaceId);
                        CivSurface? surface = tr.GetObject(surfaceId, OpenMode.ForRead) as CivSurface;
                        if (surface != null)
                        {
                            A.Ed.WriteMessage($"\n  - {surface.Name} (được chọn thủ công)");
                        }
                    }

                }
                catch (System.Exception surfaceException)
                {
                    A.Ed.WriteMessage($"\nLỗi khi tìm kiếm surfaces: {surfaceException.Message}");
                }

                // set target 3 - polyline/other objects
                ObjectIdCollection TagetIds_3 = [polyline.Id];

                //get target for subassembly
                SubassemblyTargetInfoCollection subassemblyTargetInfoCollection = baselineRegion.GetTargets();

                A.Ed.WriteMessage($"\nSố lượng subassembly targets: {subassemblyTargetInfoCollection.Count}");

                // Debug: Show available target groups
                A.Ed.WriteMessage($"\nTarget Groups có sẵn:");
                A.Ed.WriteMessage($"  - Group 0 (Alignments): {TagetIds_0.Count} đối tượng");
                A.Ed.WriteMessage($"  - Group 1 (Profiles): {TagetIds_1.Count} đối tượng");
                A.Ed.WriteMessage($"  - Group 2 (Surfaces): {TagetIds_2.Count} đối tượng");
                A.Ed.WriteMessage($"  - Group 3 (Polylines/Other): {TagetIds_3.Count} đối tượng");

                // Check if we have any targets available
                bool hasAnyTargets = (TagetIds_0.Count > 0) || (TagetIds_1.Count > 0) || (TagetIds_2.Count > 0) || (TagetIds_3.Count > 0);

                if (!hasAnyTargets)
                {
                    A.Ed.WriteMessage("\n‼ CẢNH BÁO: Không có target objects nào để gắn kết!");
                    A.Ed.WriteMessage("\nℹ️ Sẽ tạo corridor region mà không có target assignments.");

                    // Still try to create the corridor region without targets
                    A.Ed.WriteMessage($"\nℹ️ Đã tạo corridor region '{regionName}' không có targets.");
                    tr.Commit();
                    return;
                }

                // *** NEW: Show form to configure targets ***
                A.Ed.WriteMessage("\n=== Mở form cấu hình Target ===");

                bool useFormConfig = true; // You can make this a user choice

                if (useFormConfig && subassemblyTargetInfoCollection.Count > 0)
                {
                    try
                    {
                        // Show the form
                        var targetConfigForm = new SubassemblyTargetConfigForm(
                            subassemblyTargetInfoCollection,
                            TagetIds_0, TagetIds_1, TagetIds_2, TagetIds_3);

                        var dialogResult = Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(targetConfigForm);

                        if (dialogResult == DialogResult.OK && targetConfigForm.ConfigurationApplied)
                        {
                            A.Ed.WriteMessage("\n✅ Người dùng đã áp dụng cấu hình từ form.");

                            // Apply the configuration from form IN THIS TRANSACTION CONTEXT
                            ApplyTargetConfigurationFromForm(baselineRegion, targetConfigForm.TargetConnections,
                                TagetIds_0, TagetIds_1, TagetIds_2, TagetIds_3);
                        }
                        else
                        {
                            A.Ed.WriteMessage("\n⚠️ Người dùng đã hủy form. Áp dụng cấu hình mặc định...");
                            ApplySimpleAndReliableTargetConfiguration(baselineRegion, TagetIds_0, TagetIds_1, TagetIds_2, TagetIds_3);
                        }
                    }
                    catch (System.Exception formEx)
                    {
                        A.Ed.WriteMessage($"\n❌ Lỗi khi hiển thị form: {formEx.Message}");
                        A.Ed.WriteMessage("\n⚠️ Áp dụng cấu hình mặc định...");
                        ApplySimpleAndReliableTargetConfiguration(baselineRegion, TagetIds_0, TagetIds_1, TagetIds_2, TagetIds_3);
                    }
                }
                else
                {
                    // Fallback to automatic configuration
                    A.Ed.WriteMessage("\n=== Áp dụng cấu hình Target mặc định ===");
                    ApplySimpleAndReliableTargetConfiguration(baselineRegion, TagetIds_0, TagetIds_1, TagetIds_2, TagetIds_3);
                }

                // Add verification step
                A.Ed.WriteMessage("\n=== Kiểm tra kết quả Target configuration ===");
                var finalTargetCollection = baselineRegion.GetTargets();
                int configuredTargets = 0;
                for (int i = 0; i < finalTargetCollection.Count; i++)
                {
                    var targetInfo = finalTargetCollection[i];
                    if (targetInfo.TargetIds.Count >= 2)
                    {
                        configuredTargets++;
                        A.Ed.WriteMessage($"  ✅ Target {i}: {targetInfo.TargetIds.Count} targets configured");
                    }
                    else
                    {
                        A.Ed.WriteMessage($"  ⚠️ Target {i}: Chỉ có {targetInfo.TargetIds.Count} targets (cần cấu hình thủ công)");
                    }
                }

                if (configuredTargets == 0)
                {
                    A.Ed.WriteMessage($"\n‼ CẢNH BÁO: Không có target nào được thiết lập tự động!");
                    A.Ed.WriteMessage($"ℹ️ Bạn cần mở Corridor Properties và cấu hình targets thủ công cho subassemblies.");
                    A.Ed.WriteMessage($"ℹ️ Target groups có sẵn:");
                    A.Ed.WriteMessage($"    * Alignments: {TagetIds_0.Count} objects");
                    A.Ed.WriteMessage($"    * Profiles: {TagetIds_1.Count} objects");
                    A.Ed.WriteMessage($"    * Surfaces: {TagetIds_2.Count} objects");
                    A.Ed.WriteMessage($"    * Polylines/Other: {TagetIds_3.Count} objects");
                }
                else
                {
                    A.Ed.WriteMessage($"\n✅ Đã thiết lập targets tự động cho {configuredTargets}/{finalTargetCollection.Count} subassemblies");
                }

                A.Ed.WriteMessage($"\n✅ Đã tạo corridor region '{regionName}' thành công.");
                tr.Commit();
            }
            catch (Autodesk.AutoCAD.Runtime.Exception e)
            {
                A.Ed.WriteMessage($"\nLỗi AutoCAD: {e.Message}");
                tr.Abort();
            }
            catch (System.Exception generalEx)
            {
                A.Ed.WriteMessage($"\nLỗi: {generalEx.Message}");
                tr.Abort();
            }
        }

        public static void SetFrequencySection(BaselineRegion baselineRegion, int frequencyDistance)
        {
            baselineRegion.AppliedAssemblySetting.FrequencyAlongCurves = frequencyDistance;
            baselineRegion.AppliedAssemblySetting.FrequencyAlongProfileCurves = frequencyDistance;
            baselineRegion.AppliedAssemblySetting.FrequencyAlongSpirals = frequencyDistance;
            baselineRegion.AppliedAssemblySetting.FrequencyAlongTangents = frequencyDistance;
            baselineRegion.AppliedAssemblySetting.FrequencyAlongTargetCurves = frequencyDistance;
            baselineRegion.AppliedAssemblySetting.AppliedAdjacentToOffsetTargetStartEnd = true;
            baselineRegion.AppliedAssemblySetting.AppliedAtHorizontalGeometryPoints = true;
            baselineRegion.AppliedAssemblySetting.AppliedAtOffsetTargetGeometryPoints = true;
            baselineRegion.AppliedAssemblySetting.AppliedAtProfileGeometryPoints = true;
            baselineRegion.AppliedAssemblySetting.AppliedAtProfileHighLowPoints = true;
            baselineRegion.AppliedAssemblySetting.AppliedAtSuperelevationCriticalPoints = true;
        }
    }
}
