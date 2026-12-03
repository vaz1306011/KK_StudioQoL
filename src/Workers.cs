using System;
using System.Collections.Generic;
using System.Threading;

namespace StudioQoL
{
    /// <summary>
    /// A few background threads of our own for reading and decoding thumbnails. The game's old Mono thread pool adds
    /// threads slowly, and work the main thread is waiting for has to go before prefetching.
    /// </summary>
    internal static class Workers
    {
        private static readonly object _lock = new object();
        private static readonly Queue<Action> _urgent = new Queue<Action>();
        private static readonly Queue<Action> _normal = new Queue<Action>();
        private static bool _started;

        /// <param name="urgent">Something the main thread is waiting for, run before everything queued normally.</param>
        public static void Run(bool urgent, Action action)
        {
            lock (_lock)
            {
                (urgent ? _urgent : _normal).Enqueue(action);
                Monitor.Pulse(_lock);
                if (_started) return;
                _started = true;
            }

            var count = Math.Max(2, Math.Min(6, Environment.ProcessorCount - 1));
            for (var i = 0; i < count; i++)
                new Thread(Work) { IsBackground = true, Name = "StudioQoL worker " + i, Priority = ThreadPriority.BelowNormal }.Start();
        }

        private static void Work()
        {
            while (true)
            {
                Action action;
                lock (_lock)
                {
                    while (_urgent.Count == 0 && _normal.Count == 0) Monitor.Wait(_lock);
                    action = _urgent.Count > 0 ? _urgent.Dequeue() : _normal.Dequeue();
                }

                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    StudioQoLPlugin.Logger.LogWarning(ex);
                }
            }
        }
    }
}
