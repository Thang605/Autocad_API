using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Civil_Tool;
using MyFirstProject.Extensions;

namespace Civil3DCsharp
{
    partial class CTC_TaoCooridor_DuongDoThi_RePhai_Commands
    {
        /// <summary>
        /// Get user input from Windows Form
        /// </summary>
        private static ExecutionResult<CorridorFormData> GetUserInputFromForm(Transaction tr)
        {
            try
            {
                using (var form = new CorridorRePhai_InputForm())
                {
                    var dialogResult = Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(form);

                    if (dialogResult != DialogResult.OK || !form.FormAccepted)
                    {
                        return new ExecutionResult<CorridorFormData>
                        {
                            Success = false,
                            Message = "Người dùng đã hủy thao tác."
                        };
                    }

                    // Get basic data from form
                    ObjectId corridorId = form.SelectedCorridorId;
                    ObjectId targetId1 = form.TargetAlignment1Id;
                    ObjectId targetId2 = form.TargetAlignment2Id;
                    ObjectId assemblyId = form.SelectedAssemblyId;
                    string assemblyName = form.SelectedAssemblyName;
                    int alignmentNumber = form.NumberOfTurnAlignments;

                    // Validate objects from form
                    var corridor = tr.GetObject(corridorId, OpenMode.ForRead) as Corridor;
                    if (corridor == null)
                    {
                        return new ExecutionResult<CorridorFormData>
                        {
                            Success = false,
                            Message = "Không thể lấy đối tượng corridor."
                        };
                    }

                    var alignment1 = tr.GetObject(targetId1, OpenMode.ForRead) as Alignment;
                    var alignment2 = tr.GetObject(targetId2, OpenMode.ForRead) as Alignment;

                    if (alignment1 == null || alignment2 == null)
                    {
                        return new ExecutionResult<CorridorFormData>
                        {
                            Success = false,
                            Message = "Không thể lấy đối tượng target alignment."
                        };
                    }

                    // Log form selections
                    A.Ed.WriteMessage($"\n✓ Corridor: {corridor.Name}");
                    A.Ed.WriteMessage($"\n✓ Target Alignment 1: {alignment1.Name}");
                    A.Ed.WriteMessage($"\n✓ Target Alignment 2: {alignment2.Name}");
                    A.Ed.WriteMessage($"\n✓ Assembly: {assemblyName}");
                    A.Ed.WriteMessage($"\n✓ Số lượng đường rẽ phải: {alignmentNumber}");

                    // Now select alignment-polyline pairs from command line
                    A.Ed.WriteMessage("\n\n--- Chọn các cặp Alignment-Polyline ---");
                    var pairs = new List<AlignmentPolylinePair>();

                    for (int i = 0; i < alignmentNumber; i++)
                    {
                        A.Ed.WriteMessage($"\n\n=== Cặp {i + 1}/{alignmentNumber} ===");

                        // Select turn alignment
                        ObjectId turnAlignmentId = UserInput.GAlignmentId($"\nChọn alignment rẽ phải {i + 1}: ");
                        if (turnAlignmentId == ObjectId.Null)
                        {
                            A.Ed.WriteMessage($"\n{WARNING_INDICATOR} Bỏ qua cặp {i + 1}");
                            continue;
                        }

                        var turnAlignment = tr.GetObject(turnAlignmentId, OpenMode.ForRead) as Alignment;
                        string turnAlignmentName = turnAlignment?.Name ?? "Unknown";
                        A.Ed.WriteMessage($"\n✓ Alignment: {turnAlignmentName}");

                        // Check if alignment has profile
                        if (turnAlignment != null && turnAlignment.GetProfileIds().Count == 0)
                        {
                            A.Ed.WriteMessage($"\n{WARNING_INDICATOR} Cảnh báo: Alignment '{turnAlignmentName}' không có profile!");
                            A.Ed.WriteMessage($"\n{WARNING_INDICATOR} Bỏ qua cặp {i + 1}");
                            continue;
                        }

                        // Select polyline
                        ObjectId polylineId = UserInput.GObjId($"\nChọn polyline biên cho alignment {i + 1}: ");
                        if (polylineId == ObjectId.Null)
                        {
                            A.Ed.WriteMessage($"\n{WARNING_INDICATOR} Bỏ qua cặp {i + 1}");
                            continue;
                        }

                        var polyline = tr.GetObject(polylineId, OpenMode.ForRead) as Polyline;
                        if (polyline == null || polyline.NumberOfVertices < 2)
                        {
                            A.Ed.WriteMessage($"\n{WARNING_INDICATOR} Cần chọn Polyline có ít nhất hai đỉnh. Bỏ qua cặp {i + 1}.");
                            continue;
                        }
                        if (pairs.Any(pair => pair.AlignmentId == turnAlignmentId))
                        {
                            A.Ed.WriteMessage($"\n{WARNING_INDICATOR} Alignment này đã được chọn. Bỏ qua cặp trùng.");
                            continue;
                        }
                        string polylineName = $"Polyline_{i + 1}";
                        A.Ed.WriteMessage($"\n✓ Polyline: {polylineName}");

                        // Add pair
                        pairs.Add(new AlignmentPolylinePair
                        {
                            AlignmentId = turnAlignmentId,
                            AlignmentName = turnAlignmentName,
                            PolylineId = polylineId,
                            PolylineName = polylineName
                        });

                        A.Ed.WriteMessage($"\n✓ Đã thêm cặp {i + 1}");
                    }

                    if (pairs.Count == 0)
                    {
                        return new ExecutionResult<CorridorFormData>
                        {
                            Success = false,
                            Message = "Không có cặp alignment-polyline nào được chọn."
                        };
                    }

                    A.Ed.WriteMessage($"\n\n✓ Tổng cộng: {pairs.Count} cặp hợp lệ");

                    // Create result
                    var formData = new CorridorFormData
                    {
                        AlignmentNumber = pairs.Count,
                        CorridorId = corridorId,
                        TargetId1 = targetId1,
                        TargetId2 = targetId2,
                        AssemblyId = assemblyId,
                        AssemblyName = assemblyName,
                        AlignmentPolylinePairs = pairs
                    };

                    return new ExecutionResult<CorridorFormData>
                    {
                        Success = true,
                        Data = formData
                    };
                }
            }
            catch (System.Exception ex)
            {
                return new ExecutionResult<CorridorFormData>
                {
                    Success = false,
                    Message = $"Lỗi khi nhận input: {ex.Message}"
                };
            }
        }

        private static ExecutionResult<CorridorObjects> ValidateAndGetObjects(Transaction tr, CorridorFormData formData)
        {
            try
            {
                var corridor = tr.GetObject(formData.CorridorId, OpenMode.ForWrite) as Corridor;
                if (corridor == null)
                {
                    return new ExecutionResult<CorridorObjects>
                    {
                        Success = false,
                        Message = "Không thể lấy đối tượng corridor."
                    };
                }

                var alignment1 = tr.GetObject(formData.TargetId1, OpenMode.ForRead) as Alignment;
                var alignment2 = tr.GetObject(formData.TargetId2, OpenMode.ForRead) as Alignment;

                if (alignment1 == null || alignment2 == null)
                {
                    return new ExecutionResult<CorridorObjects>
                    {
                        Success = false,
                        Message = "Không thể lấy đối tượng target alignment."
                    };
                }

                return new ExecutionResult<CorridorObjects>
                {
                    Success = true,
                    Data = new CorridorObjects
                    {
                        Corridor = corridor,
                        Alignment1 = alignment1,
                        Alignment2 = alignment2,
                        AssemblyId = formData.AssemblyId,
                        AssemblyName = formData.AssemblyName
                    }
                };
            }
            catch (System.Exception ex)
            {
                return new ExecutionResult<CorridorObjects>
                {
                    Success = false,
                    Message = $"Lỗi khi validate và lấy objects: {ex.Message}"
                };
            }
        }

        private static void LogObjectInfo(CorridorObjects objects)
        {
            A.Ed.WriteMessage("\n\n================================================");
            A.Ed.WriteMessage("\n  THONG TIN CAU HINH");
            A.Ed.WriteMessage("\n================================================");
            A.Ed.WriteMessage($"\nCorridor: {objects.Corridor.Name}");
            A.Ed.WriteMessage($"Target 1: {objects.Alignment1.Name}");
            A.Ed.WriteMessage($"Target 2: {objects.Alignment2.Name}");
            A.Ed.WriteMessage($"Assembly: {objects.AssemblyName}");
            A.Ed.WriteMessage("\n================================================\n");
        }
    }
}
