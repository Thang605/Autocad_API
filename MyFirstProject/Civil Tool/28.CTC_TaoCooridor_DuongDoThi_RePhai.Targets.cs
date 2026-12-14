using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Civil_Tool;
using MyFirstProject.Extensions;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;

namespace Civil3DCsharp
{
    partial class CTC_TaoCooridor_DuongDoThi_RePhai_Commands
    {
        /// <summary>
        /// Applies a simple and reliable target configuration
        /// Uses direct assignment approach with proper target type matching
        /// </summary>
        private static void ApplySimpleAndReliableTargetConfiguration(BaselineRegion baselineRegion,
            ObjectIdCollection TagetIds_0, ObjectIdCollection TagetIds_1, ObjectIdCollection TagetIds_2, ObjectIdCollection TagetIds_3)
        {
            try
            {
                var targetInfoCollection = baselineRegion.GetTargets();
                A.Ed.WriteMessage($"\nSố lượng subassembly targets cần cấu hình: {targetInfoCollection.Count}");

                if (targetInfoCollection.Count == 0)
                {
                    A.Ed.WriteMessage($"\nℹ️ Không có subassembly targets để cấu hình.");
                    return;
                }

                A.Ed.WriteMessage($"\nTarget objects available:");
                A.Ed.WriteMessage($"  - Alignments (TagetIds_0): {TagetIds_0.Count} objects");
                A.Ed.WriteMessage($"  - Profiles (TagetIds_1): {TagetIds_1.Count} objects");
                A.Ed.WriteMessage($"  - Surfaces (TagetIds_2): {TagetIds_2.Count} objects");
                A.Ed.WriteMessage($"  - Polylines/Other (TagetIds_3): {TagetIds_3.Count} objects");

                // First, show the subassembly types for debugging
                A.Ed.WriteMessage($"\n--- Debug: Subassembly Target Types ---");
                for (int i = 0; i < targetInfoCollection.Count; i++)
                {
                    try
                    {
                        string targetType = targetInfoCollection[i].TargetType.ToString();
                        A.Ed.WriteMessage($"Target {i}: {targetType}");
                    }
                    catch (System.Exception ex)
                    {
                        A.Ed.WriteMessage($"Target {i}: Could not get TargetType - {ex.Message}");
                    }
                }

                int successfulTargets = 0;
                int skippedTargets = 0;

                for (int i = 0; i < targetInfoCollection.Count; i++)
                {
                    var targetInfo = targetInfoCollection[i];

                    try
                    {
                        A.Ed.WriteMessage($"\n--- Processing Target {i} ---");
                        A.Ed.WriteMessage($"  Initial TargetIds count: {targetInfo.TargetIds.Count}");

                        // Get target type to determine appropriate objects
                        string targetType;
                        try
                        {
                            targetType = targetInfo.TargetType.ToString();
                            A.Ed.WriteMessage($"  Target type: {targetType}");
                        }
                        catch
                        {
                            A.Ed.WriteMessage($"  Could not determine target type, skipping...");
                            skippedTargets++;
                            continue;
                        }

                        // Select appropriate target collection based on type
                        ObjectIdCollection appropriateTargets = null;
                        string targetDescription = "";

                        if (targetType.Contains("Elevation"))
                        {
                            appropriateTargets = TagetIds_1; // Profiles for elevation
                            targetDescription = "Profiles";
                        }
                        else if (targetType.Contains("Offset"))
                        {
                            appropriateTargets = TagetIds_0; // Alignments for offset
                            targetDescription = "Alignments";
                        }
                        else if (targetType.Contains("Surface"))
                        {
                            appropriateTargets = TagetIds_2; // Surfaces for surface targets
                            targetDescription = "Surfaces";
                        }
                        else
                        {
                            // For unknown types, try polylines/other first, then fallback
                            appropriateTargets = TagetIds_3.Count > 0 ? TagetIds_3 :
                                                 TagetIds_0.Count > 0 ? TagetIds_0 :
                                                 TagetIds_1.Count > 0 ? TagetIds_1 : TagetIds_2;
                            targetDescription = "Mixed/Other";
                        }

                        if (appropriateTargets == null || appropriateTargets.Count == 0)
                        {
                            A.Ed.WriteMessage($"  ⚠️ Không có targets phù hợp cho {targetType}");
                            skippedTargets++;
                            continue;
                        }

                        // Create new ObjectIdCollection with appropriate targets
                        ObjectIdCollection newTargetIds = new ObjectIdCollection();

                        if (appropriateTargets.Count >= 2)
                        {
                            // Use first 2 targets from the appropriate collection
                            newTargetIds.Add(appropriateTargets[0]);
                            newTargetIds.Add(appropriateTargets[1]);
                            A.Ed.WriteMessage($"  Created collection with 2 {targetDescription} targets");
                        }
                        else if (appropriateTargets.Count == 1)
                        {
                            // Keep a single target without duplicate IDs
                            newTargetIds.Add(appropriateTargets[0]);
                            A.Ed.WriteMessage($"  Created collection with 1 {targetDescription} target");
                        }
                        else
                        {
                            A.Ed.WriteMessage($"  ⚠️ Target {i}: Không có {targetDescription} targets khả dụng");
                            skippedTargets++;
                            continue;
                        }

                        // Direct assignment
                        A.Ed.WriteMessage($"  Assigning {targetDescription} collection directly to TargetIds...");
                        targetInfo.TargetIds = newTargetIds;
                        A.Ed.WriteMessage($"  ✅ Gán trực tiếp hoàn tất");
                        A.Ed.WriteMessage($"  Final TargetIds count: {targetInfo.TargetIds.Count}");

                        // Set properties AFTER targets are assigned
                        if (targetInfo.TargetIds.Count >= 2)
                        {
                            try
                            {
                                targetInfo.TargetToOption = SubassemblyTargetToOption.Nearest;
                                A.Ed.WriteMessage($"  ✅ Đặt TargetToOption thành Nearest");
                            }
                            catch (System.Exception propertyEx)
                            {
                                A.Ed.WriteMessage($"  Warning: Could not set TargetToOption - {propertyEx.Message}");
                            }
                        }

                        A.Ed.WriteMessage($"  ✅ Target {i} ({targetType}): Cấu hình thành công với {targetDescription}");
                        successfulTargets++;
                    }
                    catch (System.Exception targetException)
                    {
                        A.Ed.WriteMessage($"  ❌ Target {i}: Lỗi - {targetException.Message}");
                        throw;
                    }
                }

                A.Ed.WriteMessage($"\n--- Applying configuration to baseline region ---");
                A.Ed.WriteMessage($"Total processed targets: {successfulTargets}");
                A.Ed.WriteMessage($"Skipped targets: {skippedTargets}");

                // Apply the configuration to the baseline region
                try
                {
                    baselineRegion.SetTargets(targetInfoCollection);
                    A.Ed.WriteMessage($"\n✅ Gọi SetTargets() thành công!");
                    A.Ed.WriteMessage($"    - Đã xử lý: {successfulTargets}/{targetInfoCollection.Count} targets");
                    if (skippedTargets > 0)
                    {
                        A.Ed.WriteMessage($"    - Bỏ qua: {skippedTargets} targets (lỗi cấu hình)");
                    }
                }
                catch (System.Exception setTargetsException)
                {
                    A.Ed.WriteMessage($"\n❌ SetTargets() thất bại: {setTargetsException.Message}");
                    throw;
                }
            }
            catch (System.Exception generalException)
            {
                A.Ed.WriteMessage($"\nLỗi tổng quát trong cấu hình target: {generalException.Message}");
                throw;
            }
        }

        /// <summary>
        /// Apply target configuration from SavedConnections (primitives only)
        /// This can work across transactions since it doesn't depend on SubassemblyTargetInfo objects
        /// </summary>
        private static void ApplyTargetConfigurationFromSaved(BaselineRegion baselineRegion,
            List<SavedTargetConnection> savedConnections,
            ObjectIdCollection TagetIds_0, ObjectIdCollection TagetIds_1, ObjectIdCollection TagetIds_2, ObjectIdCollection TagetIds_3)
        {
            if (savedConnections.Count == 0)
            {
                A.Ed.WriteMessage("\n⚠️ Không có saved connections.");
                return;
            }

            try
            {
                // Get a fresh copy of targets from baseline region (in current transaction)
                var targetInfoCollection = baselineRegion.GetTargets();

                A.Ed.WriteMessage("\n=== Áp dụng cấu hình từ SavedConnections ===");
                A.Ed.WriteMessage($"\nSố lượng subassembly targets: {targetInfoCollection.Count}");
                A.Ed.WriteMessage($"\nSố lượng saved connections: {savedConnections.Count}");

                int successCount = 0;

                foreach (var savedConn in savedConnections)
                {
                    try
                    {
                        if (savedConn.SubassemblyIndex < 0 || savedConn.SubassemblyIndex >= targetInfoCollection.Count)
                        {
                            throw new InvalidOperationException($"Target index {savedConn.SubassemblyIndex} ngoài phạm vi.");
                        }

                        var targetInfo = targetInfoCollection[savedConn.SubassemblyIndex];
                        A.Ed.WriteMessage($"\n\nTarget {savedConn.SubassemblyIndex}:");

                        // Get appropriate target collection based on GroupId
                        ObjectIdCollection? selectedTargets = savedConn.TargetGroupId switch
                        {
                            0 => TagetIds_0,
                            1 => TagetIds_1,
                            2 => TagetIds_2,
                            3 => TagetIds_3,
                            _ => null
                        };

                        if (selectedTargets == null || selectedTargets.Count == 0)
                        {
                            A.Ed.WriteMessage($"\n  ⚠️ Không gắn kết (GroupId={savedConn.TargetGroupId})");
                            continue;
                        }

                        string groupName = savedConn.TargetGroupId switch
                        {
                            0 => "Alignments",
                            1 => "Profiles",
                            2 => "Surfaces",
                            3 => "Polylines",
                            _ => "Unknown"
                        };
                        A.Ed.WriteMessage($"\n  - Gắn kết với: {groupName} ({selectedTargets.Count} đối tượng)");

                        // Create NEW ObjectIdCollection
                        ObjectIdCollection newTargetIds = new ObjectIdCollection();

                        // Add new targets
                        if (selectedTargets.Count >= 2)
                        {
                            newTargetIds.Add(selectedTargets[0]);
                            newTargetIds.Add(selectedTargets[1]);
                        }
                        else if (selectedTargets.Count == 1)
                        {
                            newTargetIds.Add(selectedTargets[0]);
                            // A single target is valid; do not duplicate its ObjectId.
                        }

                        // Assign NEW collection
                        targetInfo.TargetIds = newTargetIds;

                        // Set target option
                        if (newTargetIds.Count > 1)
                            targetInfo.TargetToOption = (SubassemblyTargetToOption)savedConn.TargetOption;
                        A.Ed.WriteMessage($"\n  - Tùy chọn: {(SubassemblyTargetToOption)savedConn.TargetOption}");
                        A.Ed.WriteMessage($"\n  - TargetIds count: {targetInfo.TargetIds.Count}");

                        successCount++;
                    }
                    catch (System.Exception ex)
                    {
                        A.Ed.WriteMessage($"\n  ❌ Lỗi khi áp dụng target {savedConn.SubassemblyIndex}: {ex.Message}");
                        throw;
                    }
                }

                // Apply to baseline region
                A.Ed.WriteMessage($"\n\n--- Gọi SetTargets() trên baseline region ---");
                baselineRegion.SetTargets(targetInfoCollection);

                A.Ed.WriteMessage($"\n✅ Đã áp dụng cấu hình từ saved connections cho {successCount}/{savedConnections.Count} targets.");
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n❌ Lỗi khi áp dụng saved connections: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Apply target configuration from form's TargetConnections
        /// This executes in the transaction context where BaselineRegion was created
        /// </summary>
        private static void ApplyTargetConfigurationFromForm(BaselineRegion baselineRegion,
            List<TargetConnection> targetConnections,
            ObjectIdCollection TagetIds_0, ObjectIdCollection TagetIds_1, ObjectIdCollection TagetIds_2, ObjectIdCollection TagetIds_3)
        {
            if (targetConnections.Count == 0)
            {
                A.Ed.WriteMessage("\n⚠️ Không có target connections từ form.");
                return;
            }

            try
            {
                // Get a fresh copy of targets from baseline region (in current transaction)
                var targetInfoCollection = baselineRegion.GetTargets();

                A.Ed.WriteMessage("\n=== Áp dụng cấu hình từ Form ===");
                A.Ed.WriteMessage($"\nSố lượng subassembly targets: {targetInfoCollection.Count}");
                A.Ed.WriteMessage($"\nSố lượng connections từ form: {targetConnections.Count}");

                int successCount = 0;

                foreach (var connection in targetConnections)
                {
                    try
                    {
                        // Validate index
                        if (connection.SubassemblyIndex < 0 || connection.SubassemblyIndex >= targetInfoCollection.Count)
                        {
                            A.Ed.WriteMessage($"\n⚠️ Target index {connection.SubassemblyIndex} ngoài phạm vi.");
                            continue;
                        }

                        var targetInfo = targetInfoCollection[connection.SubassemblyIndex];

                        A.Ed.WriteMessage($"\n\nTarget {connection.SubassemblyIndex}:");

                        // Get appropriate target collection based on user's choice
                        ObjectIdCollection? selectedTargets = connection.TargetGroupId switch
                        {
                            0 => TagetIds_0,
                            1 => TagetIds_1,
                            2 => TagetIds_2,
                            3 => TagetIds_3,
                            _ => null
                        };

                        if (selectedTargets == null || selectedTargets.Count == 0)
                        {
                            A.Ed.WriteMessage($"\n  ⚠️ Không gắn kết (GroupId={connection.TargetGroupId}, không có targets)");
                            continue;
                        }

                        string groupName = connection.TargetGroupId switch
                        {
                            0 => "Alignments",
                            1 => "Profiles",
                            2 => "Surfaces",
                            3 => "Polylines",
                            _ => "Unknown"
                        };

                        A.Ed.WriteMessage($"\n  - Gắn kết với: {groupName} ({selectedTargets.Count} đối tượng)");

                        // Create NEW ObjectIdCollection
                        ObjectIdCollection newTargetIds = new ObjectIdCollection();

                        // Add targets
                        if (selectedTargets.Count >= 2)
                        {
                            newTargetIds.Add(selectedTargets[0]);
                            newTargetIds.Add(selectedTargets[1]);
                        }
                        else if (selectedTargets.Count == 1)
                        {
                            newTargetIds.Add(selectedTargets[0]);
                            // A single target is valid; do not duplicate its ObjectId.
                        }

                        // Assign NEW collection
                        targetInfo.TargetIds = newTargetIds;

                        // Set target option
                        targetInfo.TargetToOption = connection.TargetOption;
                        A.Ed.WriteMessage($"\n  - Tùy chọn: {connection.TargetOption}");
                        A.Ed.WriteMessage($"\n  - TargetIds count: {targetInfo.TargetIds.Count}");

                        successCount++;
                    }
                    catch (System.Exception ex)
                    {
                        A.Ed.WriteMessage($"\n  ❌ Lỗi khi áp dụng target {connection.SubassemblyIndex}: {ex.Message}");
                    }
                }

                // Apply to baseline region
                A.Ed.WriteMessage($"\n\n--- Gọi SetTargets() trên baseline region ---");
                baselineRegion.SetTargets(targetInfoCollection);

                A.Ed.WriteMessage($"\n✅ Đã áp dụng cấu hình từ form cho {successCount}/{targetConnections.Count} targets.");
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n❌ Lỗi khi áp dụng cấu hình từ form: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Helper method to find a surface by name in the current document
        /// </summary>
        private static ObjectId FindSurfaceByName(Transaction tr, string surfaceName)
        {
            try
            {
                var surfaceIds = A.Cdoc.GetSurfaceIds();
                foreach (ObjectId surfaceId in surfaceIds)
                {
                    CivSurface? surface = tr.GetObject(surfaceId, OpenMode.ForRead) as CivSurface;
                    if (surface != null && surface.Name.Equals(surfaceName, StringComparison.OrdinalIgnoreCase))
                    {
                        return surfaceId;
                    }
                }
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n⚠️ Lỗi khi tìm surface '{surfaceName}': {ex.Message}");
            }
            return ObjectId.Null;
        }
    }
}
