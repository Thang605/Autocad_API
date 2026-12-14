using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Extensions;
using MyFirstProject.Shared.UI;
using WinFormsComboBox = System.Windows.Forms.ComboBox;

namespace MyFirstProject.Civil_Tool
{
    public partial class CorridorRePhai_InputForm
    {
        // Static variables to remember last input values (names for fallback)
        private static string _lastCorridorName = "";
        private static string _lastTargetAlignment1Name = "";
        private static string _lastTargetAlignment2Name = "";
        private static string _lastAssemblyName = "";
        private static int _lastNumberOfAlignments = 1;

        // Remember actual ObjectIds & form size for session persistence
        private static ObjectId _lastCorridorId = ObjectId.Null;
        private static ObjectId _lastTargetAlignment1Id = ObjectId.Null;
        private static ObjectId _lastTargetAlignment2Id = ObjectId.Null;
        private static ObjectId _lastAssemblyId = ObjectId.Null;
        private static Size _lastFormSize = Size.Empty;

        private void LoadData()
        {
            if (A.Doc == null || A.Db == null || A.Cdoc == null) return;

            try
            {
                using (Transaction tr = A.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    LoadCorridors(tr);
                    LoadAlignments(tr);
                    LoadAssemblies(tr);
                    tr.Commit();
                }
            }
            catch (System.Exception ex)
            {
                A.Ed?.WriteMessage($"\nLỗi khi tải dữ liệu: {ex.Message}");
            }
        }

        private void LoadCorridors(Transaction tr)
        {
            cmbCorridor.Items.Clear();
            _corridorDict.Clear();

            try
            {
                foreach (ObjectId corridorId in A.Cdoc.CorridorCollection)
                {
                    if (corridorId.IsNull || !corridorId.IsValid || corridorId.IsErased) continue;
                    if (tr.GetObject(corridorId, OpenMode.ForRead) is Corridor corridor)
                    {
                        string name = string.IsNullOrWhiteSpace(corridor.Name) ? "Unnamed" : corridor.Name;
                        if (!_corridorDict.ContainsKey(name))
                        {
                            cmbCorridor.Items.Add(name);
                        }
                        _corridorDict[name] = corridorId;
                    }
                }

                if (cmbCorridor.Items.Count > 0)
                {
                    cmbCorridor.SelectedIndex = 0;
                }
            }
            catch (System.Exception ex)
            {
                A.Ed?.WriteMessage($"\nLỗi khi tải corridors: {ex.Message}");
            }
        }

        private void LoadAlignments(Transaction tr)
        {
            cmbTargetAlignment1.Items.Clear();
            cmbTargetAlignment2.Items.Clear();
            _alignmentDict.Clear();

            try
            {
                ObjectIdCollection alignmentIds = A.Cdoc.GetAlignmentIds();
                foreach (ObjectId alignmentId in alignmentIds)
                {
                    if (alignmentId.IsNull || !alignmentId.IsValid || alignmentId.IsErased) continue;
                    if (tr.GetObject(alignmentId, OpenMode.ForRead) is Alignment alignment)
                    {
                        string name = string.IsNullOrWhiteSpace(alignment.Name) ? "Unnamed" : alignment.Name;
                        if (!_alignmentDict.ContainsKey(name))
                        {
                            cmbTargetAlignment1.Items.Add(name);
                            cmbTargetAlignment2.Items.Add(name);
                        }
                        _alignmentDict[name] = alignmentId;
                    }
                }

                if (cmbTargetAlignment1.Items.Count > 0)
                {
                    cmbTargetAlignment1.SelectedIndex = 0;
                }

                if (cmbTargetAlignment2.Items.Count > 1)
                {
                    cmbTargetAlignment2.SelectedIndex = 1;
                }
                else if (cmbTargetAlignment2.Items.Count > 0)
                {
                    cmbTargetAlignment2.SelectedIndex = 0;
                }
            }
            catch (System.Exception ex)
            {
                A.Ed?.WriteMessage($"\nLỗi khi tải alignments: {ex.Message}");
            }
        }

        private void LoadAssemblies(Transaction tr)
        {
            cmbAssembly.Items.Clear();
            _assemblyDict.Clear();

            try
            {
                foreach (ObjectId assemblyId in A.Cdoc.AssemblyCollection)
                {
                    if (assemblyId.IsNull || !assemblyId.IsValid || assemblyId.IsErased) continue;
                    if (tr.GetObject(assemblyId, OpenMode.ForRead) is Assembly assembly)
                    {
                        string name = string.IsNullOrWhiteSpace(assembly.Name) ? "Unnamed" : assembly.Name;
                        if (!_assemblyDict.ContainsKey(name))
                        {
                            cmbAssembly.Items.Add(name);
                        }
                        _assemblyDict[name] = assemblyId;
                    }
                }

                if (cmbAssembly.Items.Count > 0)
                {
                    cmbAssembly.SelectedIndex = 0;
                }
            }
            catch (System.Exception ex)
            {
                A.Ed?.WriteMessage($"\nLỗi khi tải assemblies: {ex.Message}");
            }
        }

        /// <summary>
        /// Khôi phục lựa chọn trước (ưu tiên ObjectId thuộc đúng Database hiện hành, fallback theo tên) và kích thước form.
        /// </summary>
        private void RestoreLastSettings()
        {
            try
            {
                PersistentState.RestoreFormSize(this, _lastFormSize);
                PersistentState.SetValueSafe(numNumberOfAlignments, _lastNumberOfAlignments > 0 ? _lastNumberOfAlignments : 1);

                if (A.Doc == null || A.Db == null) return;
                Database db = A.Db;

                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    if (PersistentState.IsAlive(_lastCorridorId, db) &&
                        TryRestoreObjectById(tr, _lastCorridorId, cmbCorridor, _corridorDict))
                    {
                        // Restored by ID
                    }
                    else
                    {
                        DrawingComboBoxes.SelectByName(cmbCorridor, _lastCorridorName);
                    }

                    if (PersistentState.IsAlive(_lastTargetAlignment1Id, db) &&
                        TryRestoreObjectById(tr, _lastTargetAlignment1Id, cmbTargetAlignment1, _alignmentDict))
                    {
                        // Restored by ID
                    }
                    else
                    {
                        DrawingComboBoxes.SelectByName(cmbTargetAlignment1, _lastTargetAlignment1Name);
                    }

                    if (PersistentState.IsAlive(_lastTargetAlignment2Id, db) &&
                        TryRestoreObjectById(tr, _lastTargetAlignment2Id, cmbTargetAlignment2, _alignmentDict))
                    {
                        // Restored by ID
                    }
                    else
                    {
                        DrawingComboBoxes.SelectByName(cmbTargetAlignment2, _lastTargetAlignment2Name);
                    }

                    if (PersistentState.IsAlive(_lastAssemblyId, db) &&
                        TryRestoreObjectById(tr, _lastAssemblyId, cmbAssembly, _assemblyDict))
                    {
                        // Restored by ID
                    }
                    else
                    {
                        DrawingComboBoxes.SelectByName(cmbAssembly, _lastAssemblyName);
                    }

                    tr.Commit();
                }
            }
            catch (System.Exception ex)
            {
                A.Ed?.WriteMessage($"\nLỗi khi khôi phục giá trị: {ex.Message}");
            }
        }

        private bool TryRestoreObjectById(Transaction tr, ObjectId objId, WinFormsComboBox combo, Dictionary<string, ObjectId> dict)
        {
            try
            {
                if (!PersistentState.IsAlive(objId, A.Db)) return false;

                Autodesk.AutoCAD.DatabaseServices.DBObject obj = tr.GetObject(objId, OpenMode.ForRead);
                string name = obj switch
                {
                    Corridor corridor => string.IsNullOrWhiteSpace(corridor.Name) ? "Unnamed" : corridor.Name,
                    Alignment alignment => string.IsNullOrWhiteSpace(alignment.Name) ? "Unnamed" : alignment.Name,
                    Assembly assembly => string.IsNullOrWhiteSpace(assembly.Name) ? "Unnamed" : assembly.Name,
                    _ => ""
                };

                if (string.IsNullOrEmpty(name)) return false;

                dict[name] = objId;
                if (!combo.Items.Contains(name))
                {
                    combo.Items.Add(name);
                }

                return DrawingComboBoxes.SelectByName(combo, name);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Lưu thông số, ObjectId và kích thước Form cho lần mở sau.
        /// </summary>
        private void SaveCurrentSettings()
        {
            try
            {
                _lastCorridorName = cmbCorridor.SelectedItem?.ToString() ?? "";
                _lastTargetAlignment1Name = cmbTargetAlignment1.SelectedItem?.ToString() ?? "";
                _lastTargetAlignment2Name = cmbTargetAlignment2.SelectedItem?.ToString() ?? "";
                _lastAssemblyName = cmbAssembly.SelectedItem?.ToString() ?? "";
                _lastNumberOfAlignments = (int)numNumberOfAlignments.Value;

                _lastCorridorId = _corridorDict.TryGetValue(_lastCorridorName, out ObjectId corId) ? corId : SelectedCorridorId;
                _lastTargetAlignment1Id = _alignmentDict.TryGetValue(_lastTargetAlignment1Name, out ObjectId al1Id) ? al1Id : TargetAlignment1Id;
                _lastTargetAlignment2Id = _alignmentDict.TryGetValue(_lastTargetAlignment2Name, out ObjectId al2Id) ? al2Id : TargetAlignment2Id;
                _lastAssemblyId = _assemblyDict.TryGetValue(_lastAssemblyName, out ObjectId asmId) ? asmId : SelectedAssemblyId;
                _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
            }
            catch
            {
                // Không chặn việc đóng form
            }
        }
    }
}
