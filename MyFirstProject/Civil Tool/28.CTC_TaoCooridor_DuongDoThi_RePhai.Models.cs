using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Civil_Tool;

namespace Civil3DCsharp
{
    partial class CTC_TaoCooridor_DuongDoThi_RePhai_Commands
    {
        // Helper classes
        public class CorridorFormData
        {
            public int AlignmentNumber { get; set; }
            public ObjectId CorridorId { get; set; }
            public ObjectId TargetId1 { get; set; }
            public ObjectId TargetId2 { get; set; }
            public ObjectId AssemblyId { get; set; }
            public string AssemblyName { get; set; } = "";
            public List<AlignmentPolylinePair> AlignmentPolylinePairs { get; set; } = new();
        }

        public class AlignmentPolylinePair
        {
            public ObjectId AlignmentId { get; set; }
            public string AlignmentName { get; set; } = "";
            public ObjectId PolylineId { get; set; }
            public string PolylineName { get; set; } = "";
        }

        public class CorridorObjects
        {
            public Corridor Corridor { get; set; } = null!;
            public Alignment Alignment1 { get; set; } = null!;
            public Alignment Alignment2 { get; set; } = null!;
            public ObjectId AssemblyId { get; set; }
            public string AssemblyName { get; set; } = "";
        }

        public class TargetMappingConfiguration
        {
            public ObjectId AssemblyId { get; set; } = ObjectId.Null;
            public string TargetSignature { get; set; } = "";
            public bool UseFormConfig { get; set; }
            public List<TargetConnection>? TargetConnections { get; set; }

            // Saved version (primitives only) for reuse across transactions
            public List<SavedTargetConnection>? SavedConnections { get; set; }
        }

        /// <summary>
        /// Serializable version of TargetConnection (primitives only, no Civil 3D objects)
        /// </summary>
        public class SavedTargetConnection
        {
            public int SubassemblyIndex { get; set; }
            public int TargetGroupId { get; set; }
            public int TargetOption { get; set; } // SubassemblyTargetToOption as int
        }

        public class ExecutionResult
        {
            public bool Success { get; set; }
            public string Message { get; set; } = "";
        }

        public class ExecutionResult<T> : ExecutionResult
        {
            public T Data { get; set; } = default!;
        }
    }
}
