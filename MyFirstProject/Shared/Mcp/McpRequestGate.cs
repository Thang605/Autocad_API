// (C) Copyright 2026 by T27
// Hàng đợi FIFO có giới hạn, kiểm soát đồng thời 1 tác vụ CAD và thu hồi nguyên tử trước khi chạy (P0)
// Tham khảo mẫu RequestGate (Horizun) & Interlocked retract (ctrlxbruce), viết sạch cho .NET 10.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MyFirstProject.Shared.Mcp
{
    public enum McpSlotState
    {
        Queued = 0,
        Running = 1,
        Completed = 2,
        Withdrawn = 3
    }

    public sealed class McpGateStats
    {
        public int Capacity { get; init; }
        public int QueuedCount { get; init; }
        public bool HasInFlight { get; init; }
        public string? InFlightRoute { get; init; }
        public string? InFlightOperationId { get; init; }
        public bool IsStopped { get; init; }
    }

    public sealed class McpQueueSlot
    {
        private int _state = (int)McpSlotState.Queued;
        private readonly TaskCompletionSource<object?> _tcs =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string RequestId { get; }
        public string OperationId { get; }
        public string Route { get; }
        public bool RequiresUndoCommandContext { get; }
        public DateTime QueuedUtc { get; }
        public DateTime? StartedUtc { get; private set; }
        public int AheadAtAdmission { get; }

        public McpSlotState State => (McpSlotState)Volatile.Read(ref _state);
        public bool HasStarted => State == McpSlotState.Running || State == McpSlotState.Completed;
        public bool WasWithdrawnBeforeStart => State == McpSlotState.Withdrawn;
        public Task<object?> CompletionTask => _tcs.Task;

        internal McpQueueSlot(
            string requestId,
            string operationId,
            string route,
            bool requiresUndoCommandContext,
            int aheadAtAdmission,
            DateTime queuedUtc)
        {
            RequestId = requestId;
            OperationId = operationId;
            Route = route;
            RequiresUndoCommandContext = requiresUndoCommandContext;
            AheadAtAdmission = aheadAtAdmission;
            QueuedUtc = queuedUtc;
        }

        internal bool TryTransitionToRunning(DateTime utcNow)
        {
            if (Interlocked.CompareExchange(ref _state, (int)McpSlotState.Running, (int)McpSlotState.Queued) == (int)McpSlotState.Queued)
            {
                StartedUtc = utcNow;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Thu hồi slot nếu nó CHƯA BẮT ĐẦU chạy. Trả false nếu đã bắt đầu chạy hoặc đã hoàn tất.
        /// </summary>
        public bool TryWithdrawBeforeStart()
        {
            if (Interlocked.CompareExchange(ref _state, (int)McpSlotState.Withdrawn, (int)McpSlotState.Queued) == (int)McpSlotState.Queued)
            {
                _tcs.TrySetCanceled();
                return true;
            }
            return false;
        }

        public void CompleteWithResult(object? result)
        {
            Interlocked.Exchange(ref _state, (int)McpSlotState.Completed);
            _tcs.TrySetResult(result);
        }

        public void CompleteWithException(Exception ex)
        {
            Interlocked.Exchange(ref _state, (int)McpSlotState.Completed);
            _tcs.TrySetException(ex);
        }
    }

    public sealed class McpRequestGate
    {
        private readonly object _sync = new();
        private readonly Queue<McpQueueSlot> _queue = new();
        private readonly Func<DateTime> _utcNow;
        private McpQueueSlot? _inFlight;
        private bool _stopped;

        public int Capacity { get; }

        public McpRequestGate(int capacity = 16, Func<DateTime>? utcNow = null)
        {
            Capacity = Math.Max(1, capacity);
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        public bool TryEnqueue(
            string requestId,
            string operationId,
            string route,
            bool requiresUndoCommandContext,
            out McpQueueSlot? slot,
            out string? refusalCode,
            out string? refusalMessage)
        {
            lock (_sync)
            {
                if (_stopped)
                {
                    slot = null;
                    refusalCode = "bridge_stopping";
                    refusalMessage = "MCP Bridge đang dừng, không nhận thêm yêu cầu mới. Chưa có thao tác nào chạy.";
                    return false;
                }

                PruneWithdrawnHeadLocked();
                int activeCount = CountQueuedActiveLocked() + (_inFlight != null ? 1 : 0);
                if (activeCount >= Capacity)
                {
                    slot = null;
                    refusalCode = "queue_full";
                    refusalMessage = $"Hàng đợi MCP Bridge đã đầy ({Capacity} yêu cầu). Chưa có thao tác nào chạy; vui lòng thử lại sau.";
                    return false;
                }

                slot = new McpQueueSlot(
                    requestId,
                    operationId,
                    route,
                    requiresUndoCommandContext,
                    activeCount,
                    _utcNow());
                _queue.Enqueue(slot);
                refusalCode = null;
                refusalMessage = null;
                return true;
            }
        }

        /// <summary>
        /// Lấy đúng 1 yêu cầu đang chờ để thực thi nếu chưa có yêu cầu nào đang chạy (InFlight == null).
        /// </summary>
        public McpQueueSlot? TryTakeNext()
        {
            lock (_sync)
            {
                if (_inFlight != null)
                    return null;

                while (_queue.Count > 0)
                {
                    McpQueueSlot next = _queue.Dequeue();
                    if (next.TryTransitionToRunning(_utcNow()))
                    {
                        _inFlight = next;
                        return next;
                    }
                }
                return null;
            }
        }

        public bool TryWithdraw(McpQueueSlot slot)
        {
            lock (_sync)
            {
                return slot.TryWithdrawBeforeStart();
            }
        }

        public void ReleaseInFlight(McpQueueSlot slot)
        {
            lock (_sync)
            {
                if (ReferenceEquals(_inFlight, slot))
                {
                    _inFlight = null;
                }
            }
        }

        public void ResetForStart()
        {
            lock (_sync)
            {
                _stopped = false;
            }
        }

        /// <summary>
        /// Ngừng nhận mới và thu hồi toàn bộ các mục đang chờ trong hàng đợi (không ảnh hưởng mục đang chạy).
        /// </summary>
        public int StopAndWithdrawQueued()
        {
            int withdrawn = 0;
            lock (_sync)
            {
                _stopped = true;
                while (_queue.Count > 0)
                {
                    McpQueueSlot s = _queue.Dequeue();
                    if (s.TryWithdrawBeforeStart())
                        withdrawn++;
                }
            }
            return withdrawn;
        }

        public McpGateStats GetStats()
        {
            lock (_sync)
            {
                return new McpGateStats
                {
                    Capacity = Capacity,
                    QueuedCount = CountQueuedActiveLocked(),
                    HasInFlight = _inFlight != null,
                    InFlightRoute = _inFlight?.Route,
                    InFlightOperationId = _inFlight?.OperationId,
                    IsStopped = _stopped
                };
            }
        }

        private void PruneWithdrawnHeadLocked()
        {
            while (_queue.Count > 0 && _queue.Peek().WasWithdrawnBeforeStart)
            {
                _queue.Dequeue();
            }
        }

        private int CountQueuedActiveLocked()
        {
            int count = 0;
            foreach (McpQueueSlot s in _queue)
            {
                if (s.State == McpSlotState.Queued) count++;
            }
            return count;
        }
    }
}
