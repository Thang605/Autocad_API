using System;
using System.Collections.Generic;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;

using MyFirstProject.Commands.CTA.ZoomVeProfileView;
using MyFirstProject.Shared.UI;

using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcadDocument = Autodesk.AutoCAD.ApplicationServices.Document;
using AcadMenuItem = Autodesk.AutoCAD.Windows.MenuItem;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using CivProfile = Autodesk.Civil.DatabaseServices.Profile;
using CivProfileView = Autodesk.Civil.DatabaseServices.ProfileView;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;

namespace MyFirstProject.Shared.Civil
{
    /// <summary>
    /// Đăng ký Flymenu chuột phải theo đối tượng (Object Context Menu) cho Alignment, ProfileView và Profile.
    /// Tự động gỡ menu của bản assembly cũ khi hot-reload để tránh nhân bản menu chuột phải.
    /// </summary>
    public static class ZoomContextMenuManager
    {
        private const string UnregisterDomainKey = "Civil3DTools.ZoomContextMenu.Unregister";
        private const string CancelIdleDomainKey = "Civil3DTools.ZoomContextMenu.CancelIdle";
        private const int MaxDirectMenuItems = 25;

        /// <summary>Loại thao tác chờ thực thi từ Flymenu chuột phải.</summary>
        public enum PendingActionKind
        {
            None = 0,
            DirectZoom = 1,
            ForceOpenForm = 2
        }

        private sealed class PendingMenuAction
        {
            public PendingMenuAction(
                Database database,
                PendingActionKind kind,
                List<ObjectId> targetIds,
                string statusMessage)
            {
                Database = database;
                Kind = kind;
                TargetIds = targetIds;
                StatusMessage = statusMessage;
                CreatedUtc = DateTime.UtcNow;
            }

            public Database Database { get; }
            public PendingActionKind Kind { get; }
            public List<ObjectId> TargetIds { get; }
            public string StatusMessage { get; }
            public DateTime CreatedUtc { get; }
        }

        private static readonly object PendingLock = new object();
        private static PendingMenuAction? _pendingAction;

        private static readonly List<(RXClass RxClass, ContextMenuExtension Extension)> _registered =
            new List<(RXClass, ContextMenuExtension)>();

        private static ContextMenuExtension? _alignmentMenu;
        private static ContextMenuExtension? _profileViewMenu;
        private static ContextMenuExtension? _profileMenu;
        private static AcadMenuItem? _pvZoomItem;
        private static AcadMenuItem? _profileZoomItem;
        private static bool _idleSubscribed;

        /// <summary>
        /// Đảm bảo Flymenu chuột phải được đăng ký khi AutoCAD sẵn sàng.
        /// </summary>
        public static void EnsureRegistered()
        {
            AppDomain domain = AppDomain.CurrentDomain;
            lock (domain)
            {
                if (domain.GetData(CancelIdleDomainKey) is Action cancelOld)
                {
                    try { cancelOld(); } catch { }
                    domain.SetData(CancelIdleDomainKey, null);
                }

                bool hasActiveDoc = false;
                try
                {
                    hasActiveDoc = AcadApp.DocumentManager?.MdiActiveDocument != null;
                }
                catch
                {
                    hasActiveDoc = false;
                }

                if (hasActiveDoc)
                {
                    RegisterInternal();
                    return;
                }

                if (!_idleSubscribed)
                {
                    _idleSubscribed = true;
                    AcadApp.Idle += OnApplicationIdleRegister;
                }
                domain.SetData(CancelIdleDomainKey, new Action(CancelIdleSubscription));
            }
        }

        /// <summary>
        /// Gỡ toàn bộ Flymenu đã đăng ký bởi bản assembly hiện tại.
        /// </summary>
        public static void Unregister()
        {
            AppDomain domain = AppDomain.CurrentDomain;
            lock (domain)
            {
                CancelIdleSubscription();
                UnregisterLocal();

                if (domain.GetData(UnregisterDomainKey) is Action current &&
                    current.Method == ((Action)Unregister).Method)
                {
                    domain.SetData(UnregisterDomainKey, null);
                }
            }
        }

        /// <summary>
        /// Lấy yêu cầu vừa chọn từ Flymenu (nếu còn hiệu lực trong vòng 5 giây và đúng bản vẽ).
        /// </summary>
        public static PendingActionKind TryConsumePendingAction(
            Database db,
            out List<ObjectId> targetIds,
            out string statusMessage)
        {
            PendingMenuAction? pending;
            lock (PendingLock)
            {
                pending = _pendingAction;
                _pendingAction = null;
            }

            if (pending != null &&
                ReferenceEquals(pending.Database, db) &&
                (DateTime.UtcNow - pending.CreatedUtc).TotalSeconds <= 5.0)
            {
                if (pending.Kind == PendingActionKind.ForceOpenForm)
                {
                    targetIds = new List<ObjectId>();
                    statusMessage = string.Empty;
                    return PendingActionKind.ForceOpenForm;
                }

                if (pending.Kind == PendingActionKind.DirectZoom && pending.TargetIds.Count > 0)
                {
                    targetIds = pending.TargetIds;
                    statusMessage = pending.StatusMessage;
                    return PendingActionKind.DirectZoom;
                }
            }

            targetIds = new List<ObjectId>();
            statusMessage = string.Empty;
            return PendingActionKind.None;
        }

        private static void OnApplicationIdleRegister(object? sender, EventArgs e)
        {
            try
            {
                if (AcadApp.DocumentManager?.MdiActiveDocument == null) return;
            }
            catch
            {
                return;
            }

            AppDomain domain = AppDomain.CurrentDomain;
            lock (domain)
            {
                CancelIdleSubscription();
                if (domain.GetData(CancelIdleDomainKey) is Action current &&
                    current.Method == ((Action)CancelIdleSubscription).Method)
                {
                    domain.SetData(CancelIdleDomainKey, null);
                }
            }

            try
            {
                RegisterInternal();
            }
            catch
            {
                // Tránh làm sập vòng lặp Idle của AutoCAD nếu môi trường chưa khởi tạo Civil 3D xong.
            }
        }

        private static void CancelIdleSubscription()
        {
            if (!_idleSubscribed) return;
            try { AcadApp.Idle -= OnApplicationIdleRegister; } catch { }
            _idleSubscribed = false;
        }

        private static void RegisterInternal()
        {
            AppDomain domain = AppDomain.CurrentDomain;
            lock (domain)
            {
                if (domain.GetData(UnregisterDomainKey) is Action unregisterOld)
                {
                    try { unregisterOld(); } catch { }
                    domain.SetData(UnregisterDomainKey, null);
                }

                UnregisterLocal();

                _alignmentMenu = new ContextMenuExtension();
                _alignmentMenu.Popup += OnAlignmentMenuPopup;
                RegisterForType(typeof(CivAlignment), _alignmentMenu);

                _profileViewMenu = new ContextMenuExtension();
                _pvZoomItem = new AcadMenuItem("Zoom về Alignment");
                _pvZoomItem.Click += OnZoomToAlignmentClick;
                _profileViewMenu.MenuItems.Add(_pvZoomItem);
                _profileViewMenu.Popup += OnProfileViewMenuPopup;
                RegisterForType(typeof(CivProfileView), _profileViewMenu);

                _profileMenu = new ContextMenuExtension();
                _profileZoomItem = new AcadMenuItem("Zoom về Alignment");
                _profileZoomItem.Click += OnZoomToAlignmentClick;
                _profileMenu.MenuItems.Add(_profileZoomItem);
                _profileMenu.Popup += OnProfileMenuPopup;
                RegisterForType(typeof(CivProfile), _profileMenu);

                domain.SetData(UnregisterDomainKey, new Action(Unregister));
            }
        }

        private static void RegisterForType(Type managedType, ContextMenuExtension extension)
        {
            try
            {
                RXClass? rxClass = RXObject.GetClass(managedType);
                if (rxClass == null) return;

                AcadApp.AddObjectContextMenuExtension(rxClass, extension);
                _registered.Add((rxClass, extension));
            }
            catch
            {
                // Bỏ qua nếu RXClass chưa sẵn sàng trong bản AutoCAD thuần không chạy Civil 3D.
            }
        }

        private static void UnregisterLocal()
        {
            if (_alignmentMenu != null)
            {
                try { _alignmentMenu.Popup -= OnAlignmentMenuPopup; } catch { }
            }
            if (_profileViewMenu != null)
            {
                try { _profileViewMenu.Popup -= OnProfileViewMenuPopup; } catch { }
            }
            if (_profileMenu != null)
            {
                try { _profileMenu.Popup -= OnProfileMenuPopup; } catch { }
            }
            if (_pvZoomItem != null)
            {
                try { _pvZoomItem.Click -= OnZoomToAlignmentClick; } catch { }
            }
            if (_profileZoomItem != null)
            {
                try { _profileZoomItem.Click -= OnZoomToAlignmentClick; } catch { }
            }

            foreach ((RXClass rxClass, ContextMenuExtension extension) in _registered)
            {
                try { AcadApp.RemoveObjectContextMenuExtension(rxClass, extension); } catch { }
                try { extension.Dispose(); } catch { }
            }

            _registered.Clear();
            _alignmentMenu = null;
            _profileViewMenu = null;
            _profileMenu = null;
            _pvZoomItem = null;
            _profileZoomItem = null;
        }

        private static void OnProfileViewMenuPopup(object? sender, EventArgs e)
        {
            UpdateZoomToAlignmentMenuItem(_pvZoomItem);
        }

        private static void OnProfileMenuPopup(object? sender, EventArgs e)
        {
            UpdateZoomToAlignmentMenuItem(_profileZoomItem);
        }

        private static void UpdateZoomToAlignmentMenuItem(AcadMenuItem? item)
        {
            if (item == null) return;

            try
            {
                AcadDocument? doc = AcadApp.DocumentManager?.MdiActiveDocument;
                if (doc == null)
                {
                    item.Text = "Zoom về Alignment";
                    item.Enabled = false;
                    return;
                }

                Database db = doc.Database;
                Editor ed = doc.Editor;
                PromptSelectionResult implied = ed.SelectImplied();
                if (implied.Status != PromptStatus.OK || implied.Value == null)
                {
                    item.Text = "Zoom về Alignment";
                    item.Enabled = true;
                    return;
                }

                string? alignmentName = null;
                bool hasSource = false;

                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    foreach (ObjectId id in implied.Value.GetObjectIds())
                    {
                        if (!PersistentState.IsAlive(id, db)) continue;

                        DBObject obj = tr.GetObject(id, OpenMode.ForRead);
                        if (obj is not CivProfileView && obj is not CivProfile) continue;

                        hasSource = true;
                        ObjectId alignId = AlignmentHelpers.TryResolveAlignmentId(obj);
                        if (PersistentState.IsAlive(alignId, db) &&
                            tr.GetObject(alignId, OpenMode.ForRead) is CivAlignment al)
                        {
                            alignmentName = al.Name;
                        }
                        break;
                    }
                    tr.Commit();
                }

                if (!string.IsNullOrEmpty(alignmentName))
                {
                    item.Text = $"Zoom về Alignment ({EscapeMnemonic(alignmentName)})";
                    item.Enabled = true;
                }
                else if (hasSource)
                {
                    item.Text = "Zoom về Alignment (Không tìm thấy)";
                    item.Enabled = false;
                }
                else
                {
                    item.Text = "Zoom về Alignment";
                    item.Enabled = true;
                }
            }
            catch
            {
                item.Text = "Zoom về Alignment";
                item.Enabled = true;
            }
        }

        private static void OnZoomToAlignmentClick(object? sender, EventArgs e)
        {
            try
            {
                AcadDocument? doc = AcadApp.DocumentManager?.MdiActiveDocument;
                doc?.SendStringToExecute("CTP_Zoom_Ve_Alignment\n", true, false, false);
            }
            catch
            {
                // Tránh ném ngoại lệ ra vòng lặp UI của AutoCAD.
            }
        }

        private static void OnAlignmentMenuPopup(object? sender, EventArgs e)
        {
            if (_alignmentMenu == null) return;

            try
            {
                _alignmentMenu.MenuItems.Clear();

                AcadDocument? doc = AcadApp.DocumentManager?.MdiActiveDocument;
                if (doc == null) return;

                Database db = doc.Database;
                Editor ed = doc.Editor;
                List<ObjectId> selectedAlignmentIds = GetSelectedAlignmentIds(db, ed);
                if (selectedAlignmentIds.Count == 0)
                {
                    _alignmentMenu.MenuItems.Add(new AcadMenuItem("(Không có Alignment nào được chọn)")
                    {
                        Enabled = false
                    });
                    return;
                }

                var allItems = new List<(string AlignName, ProfileViewInfo View)>();
                foreach (ObjectId alignId in selectedAlignmentIds)
                {
                    (string alignName, _, List<ProfileViewInfo> views) =
                        ZoomVeProfileViewService.LoadAlignmentProfileViews(db, alignId);

                    foreach (ProfileViewInfo view in views)
                    {
                        allItems.Add((alignName, view));
                    }
                }

                if (allItems.Count == 0)
                {
                    _alignmentMenu.MenuItems.Add(new AcadMenuItem("Zoom tới ProfileView (Chưa có)")
                    {
                        Enabled = false
                    });
                    return;
                }

                if (allItems.Count == 1)
                {
                    (_, ProfileViewInfo singleView) = allItems[0];
                    ObjectId pvId = singleView.Id;
                    string statusMsg = $"Đã zoom tới ProfileView '{singleView.Name}' ({singleView.StationRangeText}).";
                    string label = $"Zoom tới ProfileView ({singleView.Name} | {singleView.StationRangeText})";

                    var directItem = new AcadMenuItem(EscapeMnemonic(label));
                    directItem.Click += (s, args) => TriggerDirectZoom(new List<ObjectId> { pvId }, statusMsg);
                    _alignmentMenu.MenuItems.Add(directItem);
                    return;
                }

                var flyoutItem = new AcadMenuItem($"Zoom tới ProfileView ({allItems.Count})");
                bool multiAlign = selectedAlignmentIds.Count > 1;
                int directCount = Math.Min(allItems.Count, MaxDirectMenuItems);

                for (int i = 0; i < directCount; i++)
                {
                    (string alignName, ProfileViewInfo view) = allItems[i];
                    string rawLabel = multiAlign
                        ? $"{i + 1}. [{alignName}] {view.Name}  ({view.StationRangeText})"
                        : $"{i + 1}. {view.Name}  ({view.StationRangeText})";

                    ObjectId pvId = view.Id;
                    string statusMsg = $"Đã zoom tới ProfileView '{view.Name}' ({view.StationRangeText}).";

                    var menuItem = new AcadMenuItem(EscapeMnemonic(rawLabel));
                    menuItem.Click += (s, args) => TriggerDirectZoom(new List<ObjectId> { pvId }, statusMsg);
                    flyoutItem.MenuItems.Add(menuItem);
                }

                if (allItems.Count > MaxDirectMenuItems)
                {
                    int remaining = allItems.Count - MaxDirectMenuItems;
                    var moreItem = new AcadMenuItem($"... còn {remaining} ProfileView khác (mở hộp thoại)");
                    moreItem.Click += OnOpenProfileViewFormClick;
                    flyoutItem.MenuItems.Add(moreItem);
                }

                List<ObjectId> allIds = allItems.Select(x => x.View.Id).ToList();
                string allMsg = $"Đã zoom bao trùm toàn bộ {allIds.Count} ProfileView.";
                var zoomAllItem = new AcadMenuItem($"Zoom tất cả ProfileView ({allIds.Count})");
                zoomAllItem.Click += (s, args) => TriggerDirectZoom(allIds, allMsg);
                flyoutItem.MenuItems.Add(zoomAllItem);

                var openFormItem = new AcadMenuItem("Mở hộp thoại Zoom chi tiết...");
                openFormItem.Click += OnOpenProfileViewFormClick;
                flyoutItem.MenuItems.Add(openFormItem);

                _alignmentMenu.MenuItems.Add(flyoutItem);
            }
            catch
            {
                // Bảo vệ menu chuột phải của AutoCAD khỏi mọi ngoại lệ bất ngờ.
            }
        }

        private static List<ObjectId> GetSelectedAlignmentIds(Database db, Editor ed)
        {
            var ids = new List<ObjectId>();
            var seen = new HashSet<ObjectId>();

            PromptSelectionResult implied = ed.SelectImplied();
            if (implied.Status != PromptStatus.OK || implied.Value == null)
            {
                return ids;
            }

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in implied.Value.GetObjectIds())
                {
                    if (!PersistentState.IsAlive(id, db) || !seen.Add(id)) continue;
                    if (tr.GetObject(id, OpenMode.ForRead) is CivAlignment)
                    {
                        ids.Add(id);
                    }
                }
                tr.Commit();
            }

            return ids;
        }

        private static void TriggerDirectZoom(List<ObjectId> targetIds, string statusMessage)
        {
            try
            {
                AcadDocument? doc = AcadApp.DocumentManager?.MdiActiveDocument;
                if (doc == null) return;

                lock (PendingLock)
                {
                    _pendingAction = new PendingMenuAction(
                        doc.Database, PendingActionKind.DirectZoom, targetIds, statusMessage);
                }

                doc.SendStringToExecute("CTA_Zoom_Ve_ProfileView\n", true, false, false);
            }
            catch
            {
                // Bỏ qua nếu document không còn khả dụng.
            }
        }

        private static void OnOpenProfileViewFormClick(object? sender, EventArgs e)
        {
            try
            {
                AcadDocument? doc = AcadApp.DocumentManager?.MdiActiveDocument;
                if (doc == null) return;

                lock (PendingLock)
                {
                    _pendingAction = new PendingMenuAction(
                        doc.Database, PendingActionKind.ForceOpenForm, new List<ObjectId>(), string.Empty);
                }

                doc.SendStringToExecute("CTA_Zoom_Ve_ProfileView\n", true, false, false);
            }
            catch
            {
                // Bỏ qua nếu document không còn khả dụng.
            }
        }

        private static string EscapeMnemonic(string? text)
        {
            return string.IsNullOrEmpty(text) ? string.Empty : text.Replace("&", "&&");
        }
    }
}
