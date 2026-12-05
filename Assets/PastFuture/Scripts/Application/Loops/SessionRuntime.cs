using System;
using PastFuture.Domain.Loops;

namespace PastFuture.Application.Loops
{
    /// <summary>
    /// One play-through (Handover 16-15 SessionRuntimeState, ADR-581 subset): SessionId, definition, NextLoopSequence and
    /// the active loop. Profile, persistent knowledge, archive and loop transitions come in steps 6 and 7; the prologue
    /// and Loop 000 are out of scope (2026-12-05). Main thread only.
    /// </summary>
    public sealed class SessionRuntime : IDisposable
    {
        public SessionRuntime(SessionId id, SessionDefinition definition)
        {
            if (!id.IsValid)
            {
                throw new ArgumentException("Session id must be valid.", nameof(id));
            }

            Id = id;
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        }

        public SessionId Id { get; }

        public SessionDefinition Definition { get; }

        /// <summary>The sequence the next loop will get. Loop 001 is the first.</summary>
        public int NextLoopSequence { get; private set; } = LoopId.First.Sequence;

        /// <summary>The loop being played, or null before the first loop starts.</summary>
        public LoopRuntime ActiveLoop { get; private set; }

        /// <summary>A new session with a new random id (LOOP_T001). The Domain never makes session ids itself.</summary>
        public static SessionRuntime CreateNew(SessionDefinition definition) => new SessionRuntime(new SessionId(Guid.NewGuid()), definition);

        /// <summary>
        /// Builds, validates and activates Loop 001. If the candidate world is invalid nothing changes: no active loop and
        /// the same next sequence. Later loops start through a loop transition (step 6).
        /// </summary>
        public LoopRuntime StartFirstLoop()
        {
            if (ActiveLoop != null || NextLoopSequence != LoopId.First.Sequence)
            {
                throw new InvalidOperationException("The first loop was already started; later loops start through a loop transition (M2 step 6).");
            }

            var loop = new LoopRuntime(Id, new LoopId(NextLoopSequence), Definition);
            NextLoopSequence++;
            ActiveLoop = loop;
            return loop;
        }

        public void Dispose()
        {
            ActiveLoop?.Dispose();
        }

        public override string ToString() => $"{Id} next {NextLoopSequence}";
    }
}
