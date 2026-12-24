using System;
using System.IO;
using System.Threading;

namespace AGYWatch
{
    // The only work on a FileSystemWatcher thread is to signal a wait handle.
    // All validation, parsing and publication stay on the caller's single thread.
    public sealed class Changes : IDisposable
    {
        private readonly AutoResetEvent dirty = new AutoResetEvent(false);
        private readonly ManualResetEvent pause = new ManualResetEvent(false);
        private readonly ManualResetEvent fault = new ManualResetEvent(false);
        private readonly FileSystemWatcher files;
        private readonly FileSystemWatcher control;
        private readonly object gate = new object();
        private bool closed;

        public Changes(string logs, string state)
        {
            try
            {
                files = new FileSystemWatcher(logs, "*.jsonl");
                files.NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite;
                files.Created += OnData;
                files.Changed += OnData;
                files.Deleted += OnData;
                files.Renamed += OnData;
                files.Error += OnFault;
                control = new FileSystemWatcher(state, "PAUSE");
                control.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
                control.Created += OnPause;
                control.Renamed += OnPause;
                control.Error += OnFault;
                control.EnableRaisingEvents = true;
                files.EnableRaisingEvents = true;
            }
            catch { Dispose(); throw; }
        }

        private static bool Relevant(string name)
        {
            return String.Equals(name, "transcript.jsonl", StringComparison.OrdinalIgnoreCase) ||
                   String.Equals(name, "transcript_full.jsonl", StringComparison.OrdinalIgnoreCase);
        }
        private void Signal(EventWaitHandle handle) { lock(gate) { if (!closed) handle.Set(); } }
        private void OnData(object sender, FileSystemEventArgs e)
        {
            var move = e as RenamedEventArgs;
            if (Relevant(e.Name) || (move != null && Relevant(move.OldName))) Signal(dirty);
        }
        private void OnPause(object sender, FileSystemEventArgs e) { Signal(pause); }
        private void OnFault(object sender, ErrorEventArgs e) { Signal(fault); }
        public bool Faulted { get { return fault.WaitOne(0); } }
        public bool Ending(WaitHandle stop)
        {
            return stop.WaitOne(0) || pause.WaitOne(0) || fault.WaitOne(0);
        }
        public string Next(WaitHandle stop, int timeout)
        {
            WaitHandle[] handles = { stop, pause, fault, dirty };
            int index = WaitHandle.WaitAny(handles, timeout);
            if (index == WaitHandle.WaitTimeout) return "Timeout";
            while (index == 3)
            {
                // Coalesce a burst of writes. No timer or scan while idle.
                index = WaitHandle.WaitAny(handles, 650);
                if (index == WaitHandle.WaitTimeout) return "Changed";
            }
            return index == 2 ? "Fault" : "Stop";
        }
        public void Dispose()
        {
            lock(gate) { if (closed) return; closed = true; }
            if (files != null) files.Dispose();
            if (control != null) control.Dispose();
            dirty.Dispose(); pause.Dispose(); fault.Dispose();
        }
    }
}
