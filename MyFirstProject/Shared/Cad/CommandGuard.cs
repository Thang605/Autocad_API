using System;

using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MyFirstProject.Shared.Cad
{
    /// <summary>
    /// Khung chạy chuẩn cho thân lệnh <c>[CommandMethod]</c> (quy tắc AGENTS.md - Sentinel):
    /// kiểm tra Document null, bắt mọi ngoại lệ và báo ra command line thay vì làm sập AutoCAD.
    /// <code>
    /// [CommandMethod("CTT_Ten_Lenh")]
    /// public static void Execute() => CommandGuard.Run("CTT_Ten_Lenh", (doc, db, ed) => { ... });
    /// </code>
    /// </summary>
    public static class CommandGuard
    {
        /// <param name="commandName">Tên lệnh, dùng làm tiền tố thông báo.</param>
        /// <param name="body">Thân lệnh.</param>
        /// <param name="lockDocument">
        /// true khi gọi từ ngữ cảnh modeless (PaletteSet, Form không modal, sự kiện) để tránh eLockViolation.
        /// Lệnh chạy từ command line đã được AutoCAD tự khóa document.
        /// </param>
        public static void Run(string commandName, Action<Document, Database, Editor> body, bool lockDocument = false)
        {
            if (body == null) return;
            Document? doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null || doc.IsDisposed) return;

            Editor ed = doc.Editor;
            try
            {
                using (DocumentLock? docLock = lockDocument ? doc.LockDocument() : null)
                {
                    body(doc, doc.Database, ed);
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex)
            {
                TryWriteMessage(ed, $"\n[{commandName}] Lỗi AutoCAD ({ex.ErrorStatus}): {ex.Message}");
            }
            catch (System.Exception ex)
            {
                TryWriteMessage(ed, $"\n[{commandName}] Lỗi: {ex.Message}");
            }
        }

        /// <summary>Phiên bản trả về giá trị của <see cref="Run"/>.</summary>
        public static T Run<T>(string commandName, Func<Document, Database, Editor, T> body, T defaultValue = default!, bool lockDocument = false)
        {
            if (body == null) return defaultValue;
            Document? doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null || doc.IsDisposed) return defaultValue;

            Editor ed = doc.Editor;
            try
            {
                using (DocumentLock? docLock = lockDocument ? doc.LockDocument() : null)
                {
                    return body(doc, doc.Database, ed);
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex)
            {
                TryWriteMessage(ed, $"\n[{commandName}] Lỗi AutoCAD ({ex.ErrorStatus}): {ex.Message}");
                return defaultValue;
            }
            catch (System.Exception ex)
            {
                TryWriteMessage(ed, $"\n[{commandName}] Lỗi: {ex.Message}");
                return defaultValue;
            }
        }

        private static void TryWriteMessage(Editor ed, string message)
        {
            try
            {
                ed.WriteMessage(message);
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Autodesk.AutoCAD.Runtime.Exception)
            {
            }
        }
    }
}
