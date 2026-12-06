using System;
using System.Collections.Generic;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Scheduling
{
    /// <summary>
    /// The loop's scheduled events (Handover 16-2 Event/Scheduler store, 16-4 Scheduler; ADR-056/057/063/064 titles,
    /// ADR-580). Holds the instances by id and by occurrence key, and a min-heap of queue entries ordered by
    /// (scheduled time, priority, entry sequence) (16-3 sort key; the phase is always 4). An entry is valid only while
    /// its instance is Scheduled with the same ScheduleVersion; deferring pushes a new entry and leaves the old one
    /// stale, cancelling or finishing makes it stale. Stale entries are dropped when they reach the top.
    /// Changed only by <see cref="ScheduleOperations"/> inside a world commit; everyone else reads.
    /// </summary>
    public sealed class EventScheduleStore
    {
        private readonly Dictionary<ScheduledEventId, ScheduledEvent> _events = new Dictionary<ScheduledEventId, ScheduledEvent>();
        private readonly Dictionary<OccurrenceKey, ScheduledEventId> _byOccurrence = new Dictionary<OccurrenceKey, ScheduledEventId>();
        private readonly List<Entry> _heap = new List<Entry>();

        internal EventScheduleStore()
        {
        }

        /// <summary>Instances of every status.</summary>
        public int Count => _events.Count;

        /// <summary>Queue entries including stale ones not yet dropped, for debugging.</summary>
        public int QueueLength => _heap.Count;

        /// <summary>The id the next scheduled event will get.</summary>
        public long NextIdValue { get; private set; } = 1;

        /// <summary>The sequence the next queue entry will get (tie-breaker after time and priority).</summary>
        public long NextEntrySequence { get; private set; } = 1;

        public bool TryGet(ScheduledEventId id, out ScheduledEvent scheduledEvent) => _events.TryGetValue(id, out scheduledEvent);

        public bool TryGetByOccurrence(string eventType, string occurrenceIdentity, out ScheduledEvent scheduledEvent)
        {
            scheduledEvent = null;
            return _byOccurrence.TryGetValue(new OccurrenceKey(eventType, occurrenceIdentity), out var id)
                   && _events.TryGetValue(id, out scheduledEvent);
        }

        /// <summary>All instances ordered by id, for debugging and tests.</summary>
        public IReadOnlyList<ScheduledEvent> GetAll()
        {
            var list = new List<ScheduledEvent>(_events.Values);
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            return list;
        }

        /// <summary>
        /// The earliest scheduled event in queue order, if any. Drops stale entries on the way; that only cleans the
        /// derived queue (a committed stale entry can never become valid again) and does not change the world.
        /// </summary>
        public bool TryPeekNext(out ScheduledEvent scheduledEvent)
        {
            while (_heap.Count > 0)
            {
                var top = _heap[0];
                if (_events.TryGetValue(top.Id, out scheduledEvent)
                    && scheduledEvent.Status == ScheduledEventStatus.Scheduled
                    && scheduledEvent.ScheduleVersion == top.Version)
                {
                    return true;
                }

                RemoveAt(0);
            }

            scheduledEvent = null;
            return false;
        }

        internal bool ContainsOccurrence(string eventType, string occurrenceIdentity) =>
            _byOccurrence.ContainsKey(new OccurrenceKey(eventType, occurrenceIdentity));

        internal ScheduledEventId TakeNextId()
        {
            var id = new ScheduledEventId(NextIdValue);
            NextIdValue = checked(NextIdValue + 1);
            return id;
        }

        internal void SetNextIdValue(long value) => NextIdValue = value;

        internal void SetNextEntrySequence(long value) => NextEntrySequence = value;

        internal void Add(ScheduledEvent scheduledEvent)
        {
            _events.Add(scheduledEvent.Id, scheduledEvent);
            _byOccurrence.Add(new OccurrenceKey(scheduledEvent.EventType, scheduledEvent.OccurrenceIdentity), scheduledEvent.Id);
        }

        internal void Remove(ScheduledEvent scheduledEvent)
        {
            _events.Remove(scheduledEvent.Id);
            _byOccurrence.Remove(new OccurrenceKey(scheduledEvent.EventType, scheduledEvent.OccurrenceIdentity));
        }

        internal void Replace(ScheduledEvent scheduledEvent) => _events[scheduledEvent.Id] = scheduledEvent;

        /// <summary>Pushes a queue entry for the instance's current time and version; returns the entry for undo.</summary>
        internal Entry Push(ScheduledEvent scheduledEvent)
        {
            var entry = new Entry(scheduledEvent.ScheduledTime, scheduledEvent.Priority, NextEntrySequence, scheduledEvent.Id, scheduledEvent.ScheduleVersion);
            NextEntrySequence = checked(NextEntrySequence + 1);
            _heap.Add(entry);
            SiftUp(_heap.Count - 1);
            return entry;
        }

        /// <summary>Removes one entry (undo of a push). Linear search; undo is rare.</summary>
        /// <summary>
        /// The queue entries that are still current (their event is Scheduled and has the entry's version), by sequence.
        /// Stale entries are left out: a restored queue rebuilds the heap from these (16-16 "heap rebuild", ADR-588).
        /// </summary>
        internal List<Entry> GetLiveEntries()
        {
            var live = new List<Entry>();
            foreach (var entry in _heap)
            {
                if (_events.TryGetValue(entry.Id, out var scheduledEvent)
                    && scheduledEvent.Status == ScheduledEventStatus.Scheduled
                    && scheduledEvent.ScheduleVersion == entry.Version)
                {
                    live.Add(entry);
                }
            }

            live.Sort((a, b) => a.Sequence.CompareTo(b.Sequence));
            return live;
        }

        /// <summary>Puts a saved entry back with its own sequence (restore only, ADR-588).</summary>
        internal void RestoreEntry(Entry entry)
        {
            _heap.Add(entry);
            SiftUp(_heap.Count - 1);
        }

        internal void RemoveEntry(Entry entry)
        {
            var index = _heap.IndexOf(entry);
            if (index >= 0)
            {
                RemoveAt(index);
            }
        }

        private void RemoveAt(int index)
        {
            var last = _heap.Count - 1;
            if (index != last)
            {
                _heap[index] = _heap[last];
            }

            _heap.RemoveAt(last);
            if (index < _heap.Count)
            {
                SiftDown(index);
                SiftUp(index);
            }
        }

        private void SiftUp(int index)
        {
            while (index > 0)
            {
                var parent = (index - 1) / 2;
                if (_heap[index].CompareTo(_heap[parent]) >= 0)
                {
                    return;
                }

                Swap(index, parent);
                index = parent;
            }
        }

        private void SiftDown(int index)
        {
            while (true)
            {
                var left = (2 * index) + 1;
                if (left >= _heap.Count)
                {
                    return;
                }

                var smallest = left;
                var right = left + 1;
                if (right < _heap.Count && _heap[right].CompareTo(_heap[left]) < 0)
                {
                    smallest = right;
                }

                if (_heap[smallest].CompareTo(_heap[index]) >= 0)
                {
                    return;
                }

                Swap(index, smallest);
                index = smallest;
            }
        }

        private void Swap(int a, int b)
        {
            var temp = _heap[a];
            _heap[a] = _heap[b];
            _heap[b] = temp;
        }

        /// <summary>One queue entry: sort key and the instance version it was pushed for.</summary>
        internal readonly struct Entry : IEquatable<Entry>, IComparable<Entry>
        {
            public Entry(GameTime time, int priority, long sequence, ScheduledEventId id, long version)
            {
                Time = time;
                Priority = priority;
                Sequence = sequence;
                Id = id;
                Version = version;
            }

            public GameTime Time { get; }

            public int Priority { get; }

            public long Sequence { get; }

            public ScheduledEventId Id { get; }

            public long Version { get; }

            public int CompareTo(Entry other)
            {
                var byTime = Time.CompareTo(other.Time);
                if (byTime != 0)
                {
                    return byTime;
                }

                var byPriority = Priority.CompareTo(other.Priority);
                return byPriority != 0 ? byPriority : Sequence.CompareTo(other.Sequence);
            }

            public bool Equals(Entry other) => Sequence == other.Sequence && Id == other.Id && Version == other.Version;

            public override bool Equals(object obj) => obj is Entry other && Equals(other);

            public override int GetHashCode() => Sequence.GetHashCode();
        }

        private readonly struct OccurrenceKey : IEquatable<OccurrenceKey>
        {
            public OccurrenceKey(string eventType, string identity)
            {
                EventType = eventType;
                Identity = identity;
            }

            public string EventType { get; }

            public string Identity { get; }

            public bool Equals(OccurrenceKey other) =>
                string.Equals(EventType, other.EventType, StringComparison.Ordinal) && string.Equals(Identity, other.Identity, StringComparison.Ordinal);

            public override bool Equals(object obj) => obj is OccurrenceKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    return ((EventType?.GetHashCode() ?? 0) * 397) ^ (Identity?.GetHashCode() ?? 0);
                }
            }
        }
    }
}
