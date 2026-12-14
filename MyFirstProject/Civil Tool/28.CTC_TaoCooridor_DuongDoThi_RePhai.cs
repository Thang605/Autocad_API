using Autodesk.AutoCAD.Runtime;
using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Extensions;
using MyFirstProject;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices.Styles;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using System.Linq;
using System.Windows.Forms;
using MyFirstProject.Civil_Tool;

// This line is not mandatory, but improves loading performances
[assembly: CommandClass(typeof(Civil3DCsharp.CTC_TaoCooridor_DuongDoThi_RePhai_Commands))]

namespace Civil3DCsharp
{
    partial class CTC_TaoCooridor_DuongDoThi_RePhai_Commands
    {
        private const string SUCCESS_INDICATOR = "[OK]";
        private const string ERROR_INDICATOR = "[X]";
        private const string WARNING_INDICATOR = "[!]";

        // Static fields to save configuration for next run
        private static TargetMappingConfiguration? _savedTargetMapping = null;
        private static string? _savedSurfaceName = null;

        [CommandMethod("CTC_Tao_Corridor_Duong_Do_Thi_Re_Phai")]
        public static void CAC_TaoCooridor_DuongDoThi_RePhai()
        {
            if (A.Doc == null) return;

            using Transaction tr = A.Db.TransactionManager.StartTransaction();
            try
            {
                var executionResult = ExecuteCorridorCreation(tr);

                if (executionResult.Success)
                {
                    tr.Commit();
                    A.Ed.WriteMessage($"\n{SUCCESS_INDICATOR} Hoàn thành: {executionResult.Message}");
                }
                else
                {
                    tr.Abort();
                    A.Ed.WriteMessage($"\n{ERROR_INDICATOR} Lỗi: {executionResult.Message}");
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception e)
            {
                A.Ed.WriteMessage($"\n{ERROR_INDICATOR} Lỗi AutoCAD: {e.Message}");
                tr.Abort();
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n{ERROR_INDICATOR} Lỗi hệ thống: {ex.Message}");
                tr.Abort();
            }
        }

        private static ExecutionResult ExecuteCorridorCreation(Transaction tr)
        {
            try
            {
                A.Ed.WriteMessage("\n================================================");
                A.Ed.WriteMessage("\n  TAO CORRIDOR RE PHAI - DUONG DO THI");
                A.Ed.WriteMessage("\n================================================");

                // Step 1: Get user input from FORM (replaced command line)
                var inputResult = GetUserInputFromForm(tr);
                if (!inputResult.Success)
                {
                    return new ExecutionResult { Success = false, Message = inputResult.Message };
                }

                var formData = inputResult.Data;
                A.Ed.WriteMessage($"\nBắt đầu tạo {formData.AlignmentNumber} corridor rẽ phải...");

                // Step 2: Validate and get required objects
                var objectsResult = ValidateAndGetObjects(tr, formData);
                if (!objectsResult.Success)
                {
                    return new ExecutionResult { Success = false, Message = objectsResult.Message };
                }

                var objects = objectsResult.Data;
                LogObjectInfo(objects);

                // Step 3: Process alignment-polyline pairs
                return ProcessAlignmentPolylinePairs(tr, formData, objects);
            }
            catch (System.Exception ex)
            {
                return new ExecutionResult
                {
                    Success = false,
                    Message = $"Lỗi không mong đợi: {ex.Message}"
                };
            }
        }

        private static ExecutionResult ProcessAlignmentPolylinePairs(Transaction tr, CorridorFormData formData, CorridorObjects objects)
        {
            int successCount = 0;
            var errors = new List<string>();

            A.Ed.WriteMessage("\n\n================================================");
            A.Ed.WriteMessage("\n  BAT DAU TAO CORRIDOR");
            A.Ed.WriteMessage("\n================================================");

            // ====== STEP 1: SELECT SURFACE ONCE FOR ALL CORRIDORS ======
            A.Ed.WriteMessage("\n\n--- Cấu hình chung cho tất cả corridors ---");
            A.Ed.WriteMessage("\n--- Chọn Surface (dùng chung) ---");

            ObjectIdCollection sharedSurfaceTargets = new ObjectIdCollection();
            try
            {
                ObjectId surfaceId = ObjectId.Null;

                // Check if we have a saved surface from previous run
                if (!string.IsNullOrEmpty(_savedSurfaceName))
                {
                    A.Ed.WriteMessage($"\n📋 Đã tìm thấy surface đã lưu: {_savedSurfaceName}");

                    // Try to find the surface by name
                    surfaceId = FindSurfaceByName(tr, _savedSurfaceName);

                    if (surfaceId != ObjectId.Null)
                    {
                        // Ask user if they want to use the saved surface
                        PromptKeywordOptions pko = new PromptKeywordOptions(
                            $"\nSử dụng surface đã lưu '{_savedSurfaceName}'? [Yes/No] <Yes>: ");
                        pko.Keywords.Add("Yes");
                        pko.Keywords.Add("No");
                        pko.Keywords.Default = "Yes";
                        pko.AllowNone = true;

                        PromptResult pkr = A.Ed.GetKeywords(pko);

                        if (pkr.Status == PromptStatus.Cancel ||
                            (pkr.StringResult == "No"))
                        {
                            // User wants to select a new surface
                            surfaceId = ObjectId.Null;
                            A.Ed.WriteMessage("\n→ Chọn surface mới...");
                        }
                        else
                        {
                            A.Ed.WriteMessage($"\n✅ Sử dụng surface đã lưu: {_savedSurfaceName}");
                        }
                    }
                    else
                    {
                        A.Ed.WriteMessage($"\n⚠️ Không tìm thấy surface '{_savedSurfaceName}' trong bản vẽ.");
                    }
                }

                // If no saved surface or user wants to select new one
                if (surfaceId == ObjectId.Null)
                {
                    surfaceId = UserInput.GSurfaceId("\nChọn surface để target taluy (dùng chung cho tất cả): ");
                }

                if (surfaceId != ObjectId.Null)
                {
                    sharedSurfaceTargets.Add(surfaceId);
                    CivSurface? surface = tr.GetObject(surfaceId, OpenMode.ForRead) as CivSurface;
                    if (surface != null)
                    {
                        // Save surface name for next run
                        _savedSurfaceName = surface.Name;
                        A.Ed.WriteMessage($"\n✅ Đã chọn surface: {surface.Name}");
                    }
                }
                else
                {
                    A.Ed.WriteMessage("\n⚠️ Không chọn surface. Sẽ bỏ qua surface targets.");
                }
            }
            catch (System.Exception surfaceException)
            {
                A.Ed.WriteMessage($"\n⚠️ Lỗi khi chọn surface: {surfaceException.Message}");
                A.Ed.WriteMessage("\n⚠️ Tiếp tục không có surface targets.");
            }

            // ====== STEP 2: CONFIGURE TARGET MAPPING ONCE ======
            A.Ed.WriteMessage("\n\n--- Cấu hình Target Mapping (dùng chung) ---");

            TargetMappingConfiguration? targetMapping = null;
            bool useFormConfig = true;

            // Get target alignments and profiles
            var profiles1 = objects.Alignment1.GetProfileIds();
            var profiles2 = objects.Alignment2.GetProfileIds();
            ObjectId profileId_1 = profiles1.Count > 0 ? profiles1[0] : ObjectId.Null;
            ObjectId profileId_2 = profiles2.Count > 0 ? profiles2[0] : ObjectId.Null;

            ObjectIdCollection sharedAlignmentTargets = new ObjectIdCollection { objects.Alignment1.Id, objects.Alignment2.Id };
            ObjectIdCollection sharedProfileTargets = new ObjectIdCollection();
            if (profileId_1 != ObjectId.Null) sharedProfileTargets.Add(profileId_1);
            if (profileId_2 != ObjectId.Null) sharedProfileTargets.Add(profileId_2);

            // We need to get a sample subassembly target collection to show the form
            // We'll use the first alignment-polyline pair to get the assembly targets
            if (formData.AlignmentNumber > 0)
            {
                var firstPair = formData.AlignmentPolylinePairs[0];
                var firstAlignment = tr.GetObject(firstPair.AlignmentId, OpenMode.ForRead) as Alignment;
                var firstPolyline = tr.GetObject(firstPair.PolylineId, OpenMode.ForRead) as Polyline;

                if (firstAlignment != null && firstPolyline != null && firstAlignment.GetProfileIds().Count > 0)
                {
                    // Create a temporary baseline region to get subassembly targets
                    Baseline? tempBaseline = null;
                    try
                    {
                        A.Ed.WriteMessage($"\n📋 Lấy thông tin subassembly targets từ assembly '{objects.AssemblyName}'...");

                        // Create temporary corridor structures to analyze assembly
                        ObjectId profileId = firstAlignment.GetProfileIds()[0];
                        Profile? profile = tr.GetObject(profileId, OpenMode.ForRead) as Profile;

                        string tempBaselineName = "TEMP_BL_" + Guid.NewGuid().ToString().Substring(0, 8);
                        tempBaseline = objects.Corridor.Baselines.Add(tempBaselineName, firstAlignment.Id, profileId);

                        // Get station range
                        var (startStation, endStation) = GetTurnRegionStations(firstAlignment);

                        string tempRegionName = "TEMP_RG_" + Guid.NewGuid().ToString().Substring(0, 8);
                        BaselineRegion tempRegion = tempBaseline.BaselineRegions.Add(tempRegionName, objects.AssemblyId, startStation, endStation);

                        // Get subassembly targets
                        SubassemblyTargetInfoCollection sampleTargets = tempRegion.GetTargets();
                        string targetSignature = string.Join("|", Enumerable.Range(0, sampleTargets.Count)
                            .Select(index => $"{sampleTargets[index].SubassemblyName}:{sampleTargets[index].TargetType}"));

                        A.Ed.WriteMessage($"\n✅ Tìm thấy {sampleTargets.Count} subassembly targets trong assembly.");

                        if (sampleTargets.Count > 0)
                        {
                            // Prepare shared polyline targets (we'll use first one as sample, will be replaced per corridor)
                            ObjectIdCollection samplePolylineTargets = new ObjectIdCollection { firstPolyline.Id };

                            // Show form to configure target mapping
                            if (useFormConfig)
                            {
                                try
                                {
                                    // Check if we have saved target mapping from previous run
                                    bool useSavedMapping = false;
                                    if (_savedTargetMapping != null && _savedTargetMapping.UseFormConfig &&
                                        _savedTargetMapping.AssemblyId == objects.AssemblyId &&
                                        _savedTargetMapping.TargetSignature == targetSignature &&
                                        _savedTargetMapping.SavedConnections != null && _savedTargetMapping.SavedConnections.Count > 0)
                                    {
                                        A.Ed.WriteMessage($"\n📋 Đã tìm thấy cấu hình target đã lưu ({_savedTargetMapping.SavedConnections.Count} targets)");

                                        // Ask user if they want to use the saved configuration
                                        PromptKeywordOptions pko = new PromptKeywordOptions(
                                            $"\nSử dụng cấu hình target đã lưu? [Yes/No] <Yes>: ");
                                        pko.Keywords.Add("Yes");
                                        pko.Keywords.Add("No");
                                        pko.Keywords.Default = "Yes";
                                        pko.AllowNone = true;

                                        PromptResult pkr = A.Ed.GetKeywords(pko);

                                        // Only open form if user explicitly says "No"
                                        // Otherwise (Enter, "Y", "Yes", or any other) use saved config
                                        if (pkr.Status == PromptStatus.Cancel ||
                                            (pkr.StringResult == "No"))
                                        {
                                            A.Ed.WriteMessage("\n→ Mở form cấu hình target mới...");
                                        }
                                        else
                                        {
                                            useSavedMapping = true;
                                            targetMapping = _savedTargetMapping;
                                            A.Ed.WriteMessage("\n✅ Sử dụng cấu hình target đã lưu.");
                                        }
                                    }

                                    // If not using saved configuration, show the form
                                    if (!useSavedMapping)
                                    {
                                        A.Ed.WriteMessage("\n\n=== Mở form cấu hình Target (dùng chung cho tất cả corridors) ===");

                                        using var targetConfigForm = new SubassemblyTargetConfigForm(
                                            sampleTargets,
                                            sharedAlignmentTargets,
                                            sharedProfileTargets,
                                            sharedSurfaceTargets,
                                            samplePolylineTargets);

                                        var dialogResult = Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(targetConfigForm);

                                        if (dialogResult == DialogResult.OK && targetConfigForm.ConfigurationApplied)
                                        {
                                            A.Ed.WriteMessage("\n✅ Người dùng đã cấu hình target mapping.");

                                            // Store the target mapping configuration
                                            targetMapping = new TargetMappingConfiguration
                                            {
                                                AssemblyId = objects.AssemblyId,
                                                TargetSignature = targetSignature,
                                                UseFormConfig = true,
                                                TargetConnections = null,
                                                // Create SavedConnections (primitives only) for next run
                                                SavedConnections = targetConfigForm.TargetConnections
                                                    .Select(tc => new SavedTargetConnection
                                                    {
                                                        SubassemblyIndex = tc.SubassemblyIndex,
                                                        TargetGroupId = tc.TargetGroupId,
                                                        TargetOption = (int)tc.TargetOption
                                                    }).ToList()
                                            };

                                            // Save for next run
                                            _savedTargetMapping = targetMapping;
                                            A.Ed.WriteMessage("\n💾 Đã lưu cấu hình target cho lần thực hiện sau.");
                                        }
                                        else
                                        {
                                            A.Ed.WriteMessage("\n⚠️ Người dùng đã hủy form. Sẽ sử dụng cấu hình mặc định.");
                                            targetMapping = new TargetMappingConfiguration
                                            {
                                                UseFormConfig = false,
                                                TargetConnections = null
                                            };
                                        }
                                    }
                                }
                                catch (System.Exception formEx)
                                {
                                    A.Ed.WriteMessage($"\n❌ Lỗi khi hiển thị form: {formEx.Message}");
                                    A.Ed.WriteMessage("\n⚠️ Sẽ sử dụng cấu hình mặc định.");
                                    targetMapping = new TargetMappingConfiguration
                                    {
                                        UseFormConfig = false,
                                        TargetConnections = null
                                    };
                                }
                            }
                            else
                            {
                                targetMapping = new TargetMappingConfiguration
                                {
                                    UseFormConfig = false,
                                    TargetConnections = null
                                };
                            }
                        }

                    }
                    catch (System.Exception ex)
                    {
                        A.Ed.WriteMessage($"\n❌ Lỗi khi lấy thông tin subassembly targets: {ex.Message}");
                        A.Ed.WriteMessage("\n⚠️ Sẽ sử dụng cấu hình mặc định.");
                        targetMapping = new TargetMappingConfiguration
                        {
                            UseFormConfig = false,
                            TargetConnections = null
                        };
                    }
                    finally
                    {
                        if (tempBaseline != null)
                            objects.Corridor.Baselines.Remove(tempBaseline);
                    }
                }
            }

            // If no target mapping configured, use default
            if (targetMapping == null)
            {
                targetMapping = new TargetMappingConfiguration
                {
                    UseFormConfig = false,
                    TargetConnections = null
                };
            }

            // ====== STEP 3: PROCESS EACH ALIGNMENT-POLYLINE PAIR ======
            A.Ed.WriteMessage("\n\n=== Bắt đầu tạo từng corridor ===");

            for (int i = 0; i < formData.AlignmentNumber; i++)
            {
                var pair = formData.AlignmentPolylinePairs[i];

                A.Ed.WriteMessage($"\n\n--- Xử lý cặp {i + 1}/{formData.AlignmentNumber} ---");

                try
                {
                    var result = ProcessSinglePairWithSharedConfig(
                        tr,
                        pair,
                        objects,
                        i,
                        sharedAlignmentTargets,
                        sharedProfileTargets,
                        sharedSurfaceTargets,
                        targetMapping);

                    if (result.Success)
                    {
                        successCount++;
                        A.Ed.WriteMessage($"\n{SUCCESS_INDICATOR} Cặp {i + 1}: Thành công!");
                    }
                    else
                    {
                        errors.Add($"Cặp {i + 1}: {result.Message}");
                        A.Ed.WriteMessage($"\n{ERROR_INDICATOR} Cặp {i + 1}: {result.Message}");
                    }
                }
                catch (System.Exception ex)
                {
                    var errorMsg = $"Lỗi: {ex.Message}";
                    errors.Add($"Cặp {i + 1}: {errorMsg}");
                    A.Ed.WriteMessage($"\n{ERROR_INDICATOR} Cặp {i + 1}: {errorMsg}");
                }
            }

            // Rebuild corridor after all baselines and regions have been created
            if (successCount > 0)
            {
                try
                {
                    A.Ed.WriteMessage("\n\n--- Rebuild Corridor ---");
                    // Upgrade corridor to write mode before rebuild
                    if (!objects.Corridor.IsWriteEnabled)
                        objects.Corridor.UpgradeOpen();
                    objects.Corridor.Rebuild();
                    A.Ed.WriteMessage($"\n{SUCCESS_INDICATOR} Đã rebuild corridor thành công.");
                }
                catch (System.Exception rebuildEx)
                {
                    return new ExecutionResult
                    {
                        Success = false,
                        Message = $"Rebuild corridor thất bại; hủy các thay đổi của lệnh: {rebuildEx.Message}"
                    };
                }
            }

            // Report results
            A.Ed.WriteMessage($"\n\n================================================");
            A.Ed.WriteMessage($"\n  KET QUA");
            A.Ed.WriteMessage($"\n================================================");
            A.Ed.WriteMessage($"\nĐã hoàn thành: {successCount}/{formData.AlignmentNumber} corridor rẽ phải");

            if (errors.Count > 0)
            {
                A.Ed.WriteMessage($"\nCó {errors.Count} lỗi xảy ra:");
                foreach (var error in errors)
                {
                    A.Ed.WriteMessage($"\n  - {error}");
                }
            }

            A.Ed.WriteMessage("\n================================================\n");

            var overallSuccess = successCount > 0;
            var message = overallSuccess
                ? $"Đã tạo thành công {successCount}/{formData.AlignmentNumber} corridor."
                : "Không có corridor nào được tạo thành công.";

            return new ExecutionResult
            {
                Success = overallSuccess,
                Message = message
            };
        }
    }
}
