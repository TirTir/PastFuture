using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Simulation
{
    /// <summary>
    /// Central simulation driver and the single writer of the loop's world (Handover 16-1 SimulationCoordinator,
    /// 16-3, 16-4; ADR-006/025/033/034 titles, ADR-578, ADR-579, ADR-580).
    /// <para>
    /// Time: each frame <see cref="Tick"/> turns elapsed real time into game-time budget on the <see cref="GameClock"/>
    /// and processes it in 1-game-second heartbeats, at most <see cref="MaxHeartbeatsPerTick"/> per call; the rest stays
    /// pending for the next frame (16-3 "CPU 예산 초과 시 cursor를 보존", nothing skipped). Hybrid boundaries (16-3,
    /// ADR-580): before a heartbeat from T to T+1s, every scheduled event time strictly between them gets its own
    /// boundary at that exact time (<see cref="ProcessingTime"/>), in time order; then the clock commits T+1s and that
    /// boundary runs.
    /// </para>
    /// <para>
    /// Commands: everyone submits to one queue (<see cref="Submit(CommandSource, EntityId, ICommandPayload, IEnumerable{CauseRef})"/>).
    /// Queued Commands run at the next processing boundary: one at the start of every Tick (frame pass) when Commands from
    /// outside are waiting (so a player's request does not wait for a heartbeat at any time scale), then one per exact
    /// event time and heartbeat. Commands submitted during processing skip the frame pass (ADR-580). At a boundary the
    /// phases run in order (<see cref="SimulationPhase"/>): physics Commands in phase 1, other Commands in phase 2, by
    /// acceptance order; scheduled events due at the boundary time in phase 4, by (time, priority, entry sequence). Each
    /// processed Command or event gets the next ExecutionSequence; Commands get a <see cref="CommandReceipt"/>, events
    /// record it on their instance. Work created during a boundary waits for the next one (new events are always later
    /// than the change that makes them). Nothing is processed while the clock is paused.
    /// </para>
    /// <para>
    /// Lifecycle (ADR-581): registered <see cref="ILifecycleWork"/> runs in phase 0 of every boundary at which it has
    /// work, including the frame pass. A time hold (<see cref="HoldTime"/>) keeps the clock at the current instant while
    /// Commands and lifecycle work still run there; a pause stops everything.
    /// </para>
    /// <para>
    /// Actors (ADR-581, ADR-585): Player and NPC Commands must name a living Actor of the world; other sources may name
    /// none. Checked when submitted and again when processed (<see cref="CommandRejection.UnknownActor"/>,
    /// <see cref="CommandRejection.ActorDead"/>).
    /// </para>
    /// <para>
    /// Loop end (ADR-585): once the world's termination is requested the world is final. The rest of that boundary still
    /// runs (same-instant results settle, but Player and NPC Commands are refused with
    /// <see cref="CommandRejection.LoopTerminated"/>); after it nothing is processed and time does not move. When the
    /// session replaces the loop it calls <see cref="Close"/>: queued Commands get <see cref="CommandRejection.LoopNotActive"/>,
    /// registrations and subscriptions are dropped, and every later submission is refused the same way.
    /// </para>
    /// <para>
    /// Faults: a handler or subscriber that throws is recorded (Faulted receipt or event) and processing goes on, so time
    /// stays consistent; the errors are thrown together as an <see cref="AggregateException"/> when the Tick ends.
    /// </para>
    /// <para>
    /// Events: facts committed through the coordinator are collected and handed to subscribers after the boundary
    /// (16-1 Domain Event). Subscribers read; they may submit Commands but may not commit directly.
    /// </para>
    /// Main thread only. Not re-entrant.
    /// </summary>
    public sealed class SimulationCoordinator
    {
        /// <summary>Provisional per-frame cap: 60 game seconds, i.e. 3 real seconds of backlog at 20×.</summary>
        public const int DefaultMaxHeartbeatsPerTick = 60;

        private readonly RuntimeWorldState _world;
        private readonly GameClock _clock;
        private readonly Dictionary<string, ICommandHandler> _handlers = new Dictionary<string, ICommandHandler>(StringComparer.Ordinal);
        private readonly Dictionary<string, IScheduledEventHandler> _eventHandlers = new Dictionary<string, IScheduledEventHandler>(StringComparer.Ordinal);
        private readonly Dictionary<string, IScheduledEventGate> _eventGates = new Dictionary<string, IScheduledEventGate>(StringComparer.Ordinal);
        private readonly List<Exception> _faults = new List<Exception>();
        private readonly List<CommandEnvelope> _pending = new List<CommandEnvelope>();
        private readonly Dictionary<CommandId, CommandEnvelope> _pendingById = new Dictionary<CommandId, CommandEnvelope>();
        private readonly Dictionary<CommandId, CommandReceipt> _receipts = new Dictionary<CommandId, CommandReceipt>();
        private readonly List<WorldEvent> _outbox = new List<WorldEvent>();
        private readonly List<Subscription> _subscribers = new List<Subscription>();
        private readonly List<ILifecycleWork> _lifecycleWork = new List<ILifecycleWork>();
        private readonly List<INpcSimulationWork> _npcWork = new List<INpcSimulationWork>();
        private readonly List<IStateReactionWork> _reactions=new List<IStateReactionWork>();

        private long _lastIssuedCommandId;
        private long _lastCommandSequence;
        private bool _inBoundary;
        private bool _dispatching;
        private string _activeWork;
        private GameTime _processingTime;
        private bool _closed;

        public SimulationCoordinator(RuntimeWorldState world, GameClock clock, int maxHeartbeatsPerTick = DefaultMaxHeartbeatsPerTick)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            if (maxHeartbeatsPerTick <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxHeartbeatsPerTick), maxHeartbeatsPerTick, "Must be positive.");
            }

            MaxHeartbeatsPerTick = maxHeartbeatsPerTick;
        }

        /// <summary>The loop's world, for reading. Change it through Commands (or <see cref="Commit"/> for system setup).</summary>
        public RuntimeWorldState World => _world;

        /// <summary>The clock, for reading. Use <see cref="Pause"/> and <see cref="SetTimeScale"/> to change it.</summary>
        public GameClock Clock => _clock;

        /// <summary>Game time processed so far. Published only after processing (16-3).</summary>
        public GameTime Now => _clock.CommittedTime;

        /// <summary>
        /// The game time of the boundary being processed (16-3 ProcessingTime): an exact event time between heartbeats,
        /// or the heartbeat time. Equal to <see cref="Now"/> outside processing.
        /// </summary>
        public GameTime ProcessingTime => _inBoundary ? _processingTime : _clock.CommittedTime;

        public int MaxHeartbeatsPerTick { get; }

        /// <summary>The phase being processed, or null outside a boundary.</summary>
        public SimulationPhase? CurrentPhase { get; private set; }

        /// <summary>Units of work processed so far in this loop (16-3 ExecutionSequence).</summary>
        public long ExecutionSequence { get; private set; }

        /// <summary>Processing boundaries run so far (frame passes and heartbeats).</summary>
        public long BoundaryCount { get; private set; }

        public int PendingCommandCount => _pending.Count;

        /// <summary>True once the loop's termination is requested: the world is final and nothing more is processed.</summary>
        public bool IsFinal => _world.LoopState.IsTerminationRequested;

        /// <summary>True after <see cref="Close"/>: the loop is no longer active.</summary>
        public bool IsClosed => _closed;

        /// <summary>Command, event, lifecycle and NPC registrations, for leak checks (LOOP_T055).</summary>
        public int RegistrationCount => _handlers.Count + _eventHandlers.Count + _eventGates.Count + _lifecycleWork.Count + _npcWork.Count + _reactions.Count;

        public int SubscriberCount => _subscribers.Count;

        public int ReceiptCount => _receipts.Count;

        /// <summary>Committed events not yet handed to subscribers.</summary>
        public int UndeliveredEventCount => _outbox.Count;

        /// <summary>True inside a boundary or while events are handed out (Tick, Commit and Close are refused then).</summary>
        public bool IsProcessing => _inBoundary || _dispatching;

        /// <summary>The last CommandId handed out by <see cref="IssueCommandId"/> (saved, ADR-588).</summary>
        public long LastIssuedCommandId => _lastIssuedCommandId;

        /// <summary>Queue order of the last submitted Command (saved, ADR-588).</summary>
        public long LastCommandSequence => _lastCommandSequence;

        /// <summary>
        /// Continues the counters of a saved loop so that new Command ids and execution sequences never repeat saved
        /// ones (ADR-588). Only before the coordinator has done anything.
        /// </summary>
        internal void RestoreCounters(long executionSequence, long boundaryCount, long lastIssuedCommandId, long lastCommandSequence)
        {
            if (ExecutionSequence != 0 || BoundaryCount != 0 || _lastIssuedCommandId != 0 || _lastCommandSequence != 0 || _receipts.Count != 0)
            {
                throw new InvalidOperationException("Counters can only be restored on a coordinator that has not run.");
            }

            if (executionSequence < 0 || boundaryCount < 0 || lastIssuedCommandId < 0 || lastCommandSequence < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(executionSequence), "Counters must not be negative.");
            }

            ExecutionSequence = executionSequence;
            BoundaryCount = boundaryCount;
            _lastIssuedCommandId = lastIssuedCommandId;
            _lastCommandSequence = lastCommandSequence;
        }

        /// <summary>
        /// Advances the simulation by elapsed real seconds. Returns the number of heartbeats processed in this call.
        /// While paused, nothing advances, no budget accrues and no Command runs.
        /// </summary>
        public int Tick(double realDeltaSeconds)
        {
            ThrowIfProcessing(nameof(Tick));
            if (_closed)
            {
                return 0;
            }

            _clock.AccumulateRealTime(realDeltaSeconds);
            if (_clock.IsPaused || IsFinal)
            {
                return 0;
            }

            if (HasExternalPending() || _outbox.Count > 0 || HasEventDueBy(Now) || HasLifecycleWork() || HasReactionWork(Now))
            {
                RunBoundary(Now, framePass: true);
            }

            var processed = 0;
            while (processed < MaxHeartbeatsPerTick && !IsFinal && _clock.CanAdvanceHeartbeat)
            {
                var target = new GameTime(checked(Now.Milliseconds + GameClock.HeartbeatMilliseconds));
                var cursor = Now;
                while (!IsFinal && TryGetNextBoundary(cursor, target, out var nextTime))
                {
                    RunBoundary(nextTime, framePass: false);
                    cursor = nextTime;
                }

                if (IsFinal)
                {
                    // The loop ended at an exact event time: time does not go on to the heartbeat (16-15).
                    break;
                }

                _clock.TryAdvanceHeartbeat();
                processed++;
                RunBoundary(Now, framePass: false);
            }

            ThrowCollectedFaults();
            return processed;
        }

        /// <summary>Registers work for phase 0. Each instance once; run in registration order (ADR-581).</summary>
        public void RegisterLifecycleWork(ILifecycleWork work)
        {
            if (work == null)
            {
                throw new ArgumentNullException(nameof(work));
            }

            if (_lifecycleWork.Contains(work))
            {
                throw new InvalidOperationException($"{work.Name} is already registered.");
            }

            _lifecycleWork.Add(work);
        }

        public void RegisterStateReactionWork(IStateReactionWork work)
        {
            if(work==null)throw new ArgumentNullException(nameof(work));
            if(_closed||_reactions.Contains(work))throw new InvalidOperationException("State reactions closed or already registered.");
            _reactions.Add(work);
        }
        private bool HasReactionWork(GameTime time)
        {foreach(var work in _reactions)if(work.HasWork(_world,time))return true;return false;}
        private void RunStateReactions(GameTime time)
        {
            foreach(var work in _reactions)
            {
                if(!work.HasWork(_world,time))continue;
                _activeWork=work.Name;
                try{work.React(new StateReactionContext(this,++ExecutionSequence));}
                catch(Exception e){_faults.Add(e);}
                finally{_activeWork=null;}
            }
        }

        public void RegisterNpcWork(INpcSimulationWork work)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));
            if (_closed || _npcWork.Contains(work)) throw new InvalidOperationException("NPC work is closed or already registered.");
            _npcWork.Add(work);
        }

        private bool TryGetNextBoundary(GameTime after, GameTime target, out GameTime next)
        {
            next = target;
            if (_world.Schedule.TryPeekNext(out var scheduled) && scheduled.ScheduledTime < next) next = scheduled.ScheduledTime;
            foreach (var work in _npcWork)
            {
                var due = work.NextBoundaryAfter(after);
                if (due.HasValue && due.Value > after && due.Value < next) next = due.Value;
            }
            return next < target;
        }

        /// <summary>Registers the handler for one scheduled event type. One handler per type.</summary>
        public void RegisterEventHandler(string eventType, IScheduledEventHandler handler)
        {
            if (string.IsNullOrEmpty(eventType))
            {
                throw new ArgumentException("Event type must not be empty.", nameof(eventType));
            }

            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            if (_eventHandlers.ContainsKey(eventType))
            {
                throw new InvalidOperationException($"A handler for event {eventType} is already registered.");
            }

            _eventHandlers.Add(eventType, handler);
        }

        /// <summary>
        /// Registers the condition gate of one scheduled event type (ADR-599). One gate per type. When an instance comes
        /// due, the gate is evaluated before the handler; it may let it run, defer it within its window, or finish it as
        /// Cancelled, Expired or Faulted.
        /// </summary>
        public void RegisterEventGate(string eventType, IScheduledEventGate gate)
        {
            if (string.IsNullOrEmpty(eventType))
            {
                throw new ArgumentException("Event type must not be empty.", nameof(eventType));
            }

            if (gate == null)
            {
                throw new ArgumentNullException(nameof(gate));
            }

            if (_closed || _eventGates.ContainsKey(eventType))
            {
                throw new InvalidOperationException($"Gates are closed or a gate for event {eventType} is already registered.");
            }

            _eventGates.Add(eventType, gate);
        }

        /// <summary>Registers the handler for one CommandType. One handler per type.</summary>
        public void RegisterHandler(string commandType, ICommandHandler handler)
        {
            if (string.IsNullOrEmpty(commandType))
            {
                throw new ArgumentException("Command type must not be empty.", nameof(commandType));
            }

            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            if (_handlers.ContainsKey(commandType))
            {
                throw new InvalidOperationException($"A handler for {commandType} is already registered.");
            }

            _handlers.Add(commandType, handler);
        }

        /// <summary>Hands out the next CommandId of this loop. Use it to submit (and resubmit) one request.</summary>
        public CommandId IssueCommandId() => new CommandId(++_lastIssuedCommandId);

        /// <summary>Issues a new CommandId and submits the request with it.</summary>
        public CommandSubmission Submit(CommandSource source, EntityId actor, ICommandPayload payload, IEnumerable<CauseRef> causes = null) =>
            Submit(IssueCommandId(), source, actor, payload, causes);

        /// <summary>
        /// Puts a Command into the queue (16-4). Checks format, ID and duplicates now; the rules are checked by the
        /// handler when it runs. The same ID with the same request returns the earlier state; with another request it is
        /// a conflict. A refused submission keeps no receipt.
        /// </summary>
        public CommandSubmission Submit(CommandId id, CommandSource source, EntityId actor, ICommandPayload payload, IEnumerable<CauseRef> causes = null)
        {
            if (!Enum.IsDefined(typeof(CommandSource), source) || payload == null || string.IsNullOrEmpty(payload.CommandType))
            {
                return new CommandSubmission(CommandSubmissionStatus.Rejected, id, CommandRejection.Malformed);
            }

            if (_closed)
            {
                return new CommandSubmission(CommandSubmissionStatus.Rejected, id, CommandRejection.LoopNotActive);
            }

            if (!id.IsValid || id.Value > _lastIssuedCommandId)
            {
                return new CommandSubmission(CommandSubmissionStatus.Rejected, id, CommandRejection.InvalidCommandId);
            }

            if (_receipts.TryGetValue(id, out var receipt))
            {
                return receipt.Command.IsSameRequest(source, actor, payload)
                    ? new CommandSubmission(CommandSubmissionStatus.AlreadyProcessed, id, CommandRejection.None)
                    : new CommandSubmission(CommandSubmissionStatus.IdConflict, id, CommandRejection.None);
            }

            if (_pendingById.TryGetValue(id, out var queued))
            {
                return queued.IsSameRequest(source, actor, payload)
                    ? new CommandSubmission(CommandSubmissionStatus.AlreadyQueued, id, CommandRejection.None)
                    : new CommandSubmission(CommandSubmissionStatus.IdConflict, id, CommandRejection.None);
            }

            if (!_handlers.ContainsKey(payload.CommandType))
            {
                return new CommandSubmission(CommandSubmissionStatus.Rejected, id, CommandRejection.UnknownCommandType);
            }

            var refusal = CheckActorAndLoop(source, actor, payload);
            if (refusal != CommandRejection.None)
            {
                return new CommandSubmission(CommandSubmissionStatus.Rejected, id, refusal);
            }

            var envelope = new CommandEnvelope(id, _world.Loop, source, actor, ProcessingTime, ++_lastCommandSequence, causes, payload, _inBoundary);
            _pending.Add(envelope);
            _pendingById.Add(id, envelope);
            return new CommandSubmission(CommandSubmissionStatus.Queued, id, CommandRejection.None);
        }

        public bool IsPending(CommandId id) => _pendingById.ContainsKey(id);

        public bool TryGetReceipt(CommandId id, out CommandReceipt receipt) => _receipts.TryGetValue(id, out receipt);

        /// <summary>
        /// Receives committed world events after each boundary, in commit order. Dispose the returned token to stop.
        /// The callback must not commit; it may submit Commands, which run at the next boundary.
        /// </summary>
        public IDisposable SubscribeWorldEvents(Action<WorldEvent> onEvent)
        {
            var subscription = new Subscription(this, onEvent ?? throw new ArgumentNullException(nameof(onEvent)));
            _subscribers.Add(subscription);
            return subscription;
        }

        /// <summary>Starts a world change at the current game time.</summary>
        public WorldChangeSetBuilder BeginChange() => _world.BeginChange(Now);

        /// <summary>
        /// Direct world commit for system setup outside Command processing (M1/M2 interim: scene item registration).
        /// Refused while a Command runs (use its <see cref="CommandContext"/>) or while events are being delivered.
        /// </summary>
        public WorldCommitResult Commit(WorldChangeSet changeSet)
        {
            if (_closed)
            {
                throw new InvalidOperationException($"{_world.Loop} is no longer active; its world does not change.");
            }

            if (_dispatching)
            {
                throw new InvalidOperationException("World event subscribers must not commit; submit a Command instead (16-1).");
            }

            if (_activeWork != null)
            {
                throw new InvalidOperationException($"{_activeWork} is being processed; commit through its context.");
            }

            return CommitAndCollect(changeSet);
        }

        /// <summary>Stops game time until the token is disposed (16-3 Pause token; nests).</summary>
        public GameClock.PauseToken Pause(string reason) => _clock.Pause(reason);

        /// <summary>
        /// Keeps game time at the current instant until the token is disposed (ADR-581). Unlike <see cref="Pause"/>, queued
        /// Commands and lifecycle work still run at that instant. Holds nest.
        /// </summary>
        public GameClock.HoldToken HoldTime(string reason) => _clock.Hold(reason);

        /// <summary>Changes game seconds per real second (Handover 1절: the 20× default is adjustable).</summary>
        public void SetTimeScale(double scale) => _clock.SetScale(scale);

        /// <summary>
        /// Ends this coordinator's service when the session replaces the loop (ADR-585, 16-15 "새 회차는 이전 scope 권한
        /// 제거, 취소, 구독 해제, 콜백 거부"). Queued Commands get a LoopNotActive receipt; handlers, lifecycle work and
        /// subscriptions are dropped; later submissions, ticks and commits are refused. Idempotent.
        /// </summary>
        public void Close()
        {
            ThrowIfProcessing(nameof(Close));
            if (_closed)
            {
                return;
            }

            _closed = true;
            foreach (var command in _pending.ToArray())
            {
                _receipts.Add(command.Id, new CommandReceipt(
                    command, CommandResultStatus.Rejected, CommandRejection.LoopNotActive, WorldRuleViolation.None, null, 0, Now, SimulationPhase.Lifecycle, 0));
            }

            _pending.Clear();
            _pendingById.Clear();
            _handlers.Clear();
            _eventHandlers.Clear();
            _eventGates.Clear();
            _lifecycleWork.Clear();
            _npcWork.Clear();
            _reactions.Clear();
            _outbox.Clear();
            foreach (var subscription in _subscribers.ToArray())
            {
                subscription.Dispose();
            }

            _faults.Clear();
        }

        internal WorldCommitResult CommitForCommand(WorldChangeSet changeSet) => CommitAndCollect(changeSet);

        internal WorldCommitResult CommitForLifecycle(WorldChangeSet changeSet) => CommitAndCollect(changeSet);

        internal WorldCommitResult CommitForNpcAction(WorldChangeSet changeSet) => CommitAndCollect(changeSet);
        internal WorldCommitResult CommitForStateReaction(WorldChangeSet changeSet) => CommitAndCollect(changeSet);

        internal void ReportFault(Exception fault) => _faults.Add(fault ?? throw new ArgumentNullException(nameof(fault)));

        private WorldCommitResult CommitAndCollect(WorldChangeSet changeSet)
        {
            var result = _world.Commit(changeSet);
            if (result.IsCommitted)
            {
                _outbox.AddRange(result.Events);
            }

            return result;
        }

        /// <param name="framePass">
        /// The extra boundary at the start of a Tick: runs only Commands submitted from outside processing (player input,
        /// adapters); work created by the simulation itself waits for its next own boundary.
        /// </param>
        private void RunBoundary(GameTime time, bool framePass)
        {
            _inBoundary = true;
            _processingTime = time;
            try
            {
                BoundaryCount++;
                var arrived = framePass ? _pending.FindAll(c => !c.SubmittedDuringProcessing).ToArray() : _pending.ToArray();

                CurrentPhase = SimulationPhase.Lifecycle;
                RunLifecycleWork();

                CurrentPhase = SimulationPhase.ActionsAndObservations;
                RunNpcWork(time, complete: true);
                foreach (var command in arrived)
                {
                    if (command.Source == CommandSource.PhysicsAdapter)
                    {
                        Process(command, SimulationPhase.ActionsAndObservations);
                    }
                }

                CurrentPhase = SimulationPhase.Commands;
                foreach (var command in arrived)
                {
                    if (command.Source != CommandSource.PhysicsAdapter)
                    {
                        Process(command, SimulationPhase.Commands);
                    }
                }

                CurrentPhase=SimulationPhase.StateReactions;
                RunStateReactions(time);
                CurrentPhase = SimulationPhase.ScheduledEvents;
                RunDueEvents(time);

                // Frame passes never introduce NPC decisions: render-frame splitting must not alter their timing.
                if (!framePass && !IsFinal)
                {
                    CurrentPhase = SimulationPhase.NpcDecisions;
                    RunNpcWork(time, complete: false);
                }
                // Phases 6~7 (follow-up, endings) have no work yet.
                CurrentPhase = null;
                Dispatch();
            }
            finally
            {
                CurrentPhase = null;
                _inBoundary = false;
            }
        }

        private void RunNpcWork(GameTime time, bool complete)
        {
            foreach (var work in _npcWork)
            {
                _activeWork = complete ? "NPC action completion" : "NPC decision";
                try
                {
                    if (complete ? work.HasActionCompletions(time) : work.HasDecisions(time))
                    {
                        ExecutionSequence++;
                        if (complete) work.CompleteActions(new NpcActionContext(this));
                        else work.Decide(time);
                    }
                }
                catch (Exception e) { _faults.Add(e); }
                finally { _activeWork = null; }
            }
        }

        private void Process(CommandEnvelope command, SimulationPhase phase)
        {
            _pending.Remove(command);
            _pendingById.Remove(command.Id);
            var sequence = ++ExecutionSequence;
            var context = new CommandContext(this, command);
            var refusal = CheckActorAndLoop(command.Source, command.Actor, command.Payload);
            if (refusal != CommandRejection.None)
            {
                // Re-checked at processing: what was true at submission may no longer be (16-4).
                _receipts.Add(command.Id, CreateReceipt(command, CommandResultStatus.Rejected, refusal, WorldRuleViolation.None, context, phase, sequence));
                return;
            }

            CommandHandlerResult result;
            _activeWork = command.Id.ToString();
            try
            {
                result = _handlers[command.CommandType].Handle(context);
            }
            catch (Exception e)
            {
                _receipts.Add(command.Id, CreateReceipt(command, CommandResultStatus.Faulted, CommandRejection.None, WorldRuleViolation.None, context, phase, sequence));
                _faults.Add(e);
                return;
            }
            finally
            {
                _activeWork = null;
            }

            _receipts.Add(command.Id, CreateReceipt(command, result.Status, result.Rejection, result.Violation, context, phase, sequence));
        }

        private CommandReceipt CreateReceipt(
            CommandEnvelope command,
            CommandResultStatus status,
            CommandRejection rejection,
            WorldRuleViolation violation,
            CommandContext context,
            SimulationPhase phase,
            long sequence)
        {
            var commit = context.CommitResult;
            var transaction = commit.HasValue && commit.Value.IsCommitted ? commit.Value.TransactionId : 0;
            return new CommandReceipt(command, status, rejection, violation, commit?.Status, transaction, ProcessingTime, phase, sequence);
        }

        private bool HasExternalPending() => _pending.Exists(c => !c.SubmittedDuringProcessing);

        private bool HasLifecycleWork() => _lifecycleWork.Exists(w => w.HasWork(_world));

        /// <summary>
        /// Player and NPC Commands need a living Actor of this world and a loop that has not ended; other sources may name
        /// none, or an Actor.
        /// </summary>
        private CommandRejection CheckActorAndLoop(CommandSource source, EntityId actor,ICommandPayload payload)
        {
            var acting = source == CommandSource.Player || source == CommandSource.Npc;
            if (!actor.IsValid)
            {
                return acting ? CommandRejection.UnknownActor : CommandRejection.None;
            }

            if (!_world.Entities.TryGetKind(actor, out var kind) || kind != EntityKind.Actor)
            {
                return CommandRejection.UnknownActor;
            }

            if (!acting)
            {
                return CommandRejection.None;
            }

            if (IsFinal)
            {
                return CommandRejection.LoopTerminated;
            }

            if(_world.Health.IsDead(actor))return CommandRejection.ActorDead;
            if(source==CommandSource.Npc&&_world.Health.IsIncapacitated(actor)&&!(payload is PastFuture.Application.Medical.CareRequestCommand))return CommandRejection.ActorIncapacitated;
            return CommandRejection.None;
        }

        /// <summary>Phase 0: every registered lifecycle work that has work now, in registration order.</summary>
        private void RunLifecycleWork()
        {
            foreach (var work in _lifecycleWork.ToArray())
            {
                if (!work.HasWork(_world))
                {
                    continue;
                }

                var sequence = ++ExecutionSequence;
                _activeWork = work.Name;
                try
                {
                    work.Run(new LifecycleContext(this, sequence));
                }
                catch (Exception e)
                {
                    _faults.Add(e);
                }
                finally
                {
                    _activeWork = null;
                }
            }
        }

        private bool HasEventDueBy(GameTime time) => _world.Schedule.TryPeekNext(out var next) && next.ScheduledTime <= time;

        /// <summary>Phase 4: runs every scheduled event due by <paramref name="time"/> in queue order.</summary>
        private void RunDueEvents(GameTime time)
        {
            while (_world.Schedule.TryPeekNext(out var due) && due.ScheduledTime <= time)
            {
                RunEvent(due);
                if (_world.Schedule.TryGet(due.Id, out var after) && !after.IsTerminal
                    && !(after.ScheduleVersion > due.ScheduleVersion && after.ScheduledTime > time))
                {
                    // Never loop on the same instance: it must be finished, or deferred past this boundary by its gate.
                    throw new InvalidOperationException($"{due} was not finished by phase 4.");
                }
            }
        }

        private void RunEvent(ScheduledEvent due)
        {
            var sequence = ++ExecutionSequence;
            var cause = CauseRef.FromScheduledEvent(due.Id);
            EventEvaluation evaluation = null;
            if (_eventGates.TryGetValue(due.EventType, out var gate))
            {
                if (!RunGate(due, gate, sequence, out evaluation))
                {
                    return;
                }
            }

            if (!_eventHandlers.TryGetValue(due.EventType, out var handler))
            {
                FinishEvent(due, ScheduledEventOutcome.NoHandler, sequence, WorldRuleViolation.None, evaluation);
                return;
            }

            var change = _world.BeginChange(ProcessingTime).CausedBy(cause);
            if (evaluation != null)
            {
                change.Add(ScheduleOperations.RecordEvaluation(due.Id, due.ScheduleVersion, evaluation));
            }

            _activeWork = due.Id.ToString();
            try
            {
                handler.Plan(new ScheduledEventContext(this, due, change, sequence));
            }
            catch (Exception e)
            {
                _faults.Add(e);
                FinishEvent(due, ScheduledEventOutcome.HandlerFault, sequence, WorldRuleViolation.None, evaluation);
                return;
            }
            finally
            {
                _activeWork = null;
            }

            change.Add(ScheduleOperations.Finish(due.Id, due.ScheduleVersion, ScheduledEventOutcome.Executed, sequence));
            var result = CommitAndCollect(change.Build());
            if (!result.IsCommitted)
            {
                // A real attempt whose effects the world refused: record the attempt only (16-4).
                FinishEvent(due, ScheduledEventOutcome.EffectRejected, sequence, result.Violation, evaluation);
            }
        }

        /// <summary>
        /// Evaluates the gate of a due event (ADR-599). Returns true with the Proceed evaluation if the event runs now;
        /// otherwise commits the evaluation with the defer or the finish and returns false.
        /// </summary>
        private bool RunGate(ScheduledEvent due, IScheduledEventGate gate, long sequence, out EventEvaluation evaluation)
        {
            evaluation = null;
            EventGateDecision decision;
            _activeWork = due.Id + " gate";
            try
            {
                decision = gate.Evaluate(new ScheduledEventGateContext(_world, due, ProcessingTime, sequence));
                if (decision == null)
                {
                    throw new InvalidOperationException($"The gate of {due.EventType} returned no decision.");
                }
            }
            catch (Exception e)
            {
                // A condition that cannot be evaluated is never treated as satisfied (16-4).
                _faults.Add(e);
                FinishEvent(due, ScheduledEventOutcome.ConditionFault, sequence, WorldRuleViolation.None,
                    new EventEvaluation(ProcessingTime, EventEvaluationDecision.Faulted, Array.Empty<EventConditionCheck>()));
                return false;
            }
            finally
            {
                _activeWork = null;
            }

            if (decision.Evaluation.Decision == EventEvaluationDecision.Proceed)
            {
                evaluation = decision.Evaluation;
                return true;
            }

            var change = _world.BeginChange(ProcessingTime)
                .CausedBy(CauseRef.FromScheduledEvent(due.Id))
                .Add(ScheduleOperations.RecordEvaluation(due.Id, due.ScheduleVersion, decision.Evaluation));
            if (decision.DeferTo.HasValue)
            {
                change.Add(ScheduleOperations.Defer(due.Id, decision.DeferTo.Value));
            }
            else
            {
                foreach (var operation in decision.Operations)
                {
                    change.Add(operation);
                }

                change.Add(ScheduleOperations.Finish(due.Id, due.ScheduleVersion, decision.FinishOutcome, sequence));
            }

            var result = CommitAndCollect(change.Build());
            if (!result.IsCommitted)
            {
                // A decision the world refuses (e.g. an invalid trace fact) must not leave the event looping.
                _faults.Add(new InvalidOperationException($"The gate decision for {due} was refused: {result}."));
                FinishEvent(due, ScheduledEventOutcome.ConditionFault, sequence, WorldRuleViolation.None,
                    new EventEvaluation(ProcessingTime, EventEvaluationDecision.Faulted, decision.Evaluation.Checks));
            }

            return false;
        }

        private void FinishEvent(ScheduledEvent due, ScheduledEventOutcome outcome, long sequence, WorldRuleViolation violation, EventEvaluation evaluation = null)
        {
            var change = _world.BeginChange(ProcessingTime).CausedBy(CauseRef.FromScheduledEvent(due.Id));
            if (evaluation != null)
            {
                change.Add(ScheduleOperations.RecordEvaluation(due.Id, due.ScheduleVersion, evaluation));
            }

            var result = CommitAndCollect(change
                .Add(ScheduleOperations.Finish(due.Id, due.ScheduleVersion, outcome, sequence, violation))
                .Build());
            if (!result.IsCommitted)
            {
                throw new InvalidOperationException($"Could not finish {due}: {result}.");
            }
        }

        private void ThrowCollectedFaults()
        {
            if (_faults.Count == 0)
            {
                return;
            }

            var faults = _faults.ToArray();
            _faults.Clear();
            throw new AggregateException("Simulation handlers or subscribers failed; see the Faulted receipts and events.", faults);
        }

        private void Dispatch()
        {
            if (_outbox.Count == 0)
            {
                return;
            }

            var events = _outbox.ToArray();
            _outbox.Clear();
            var subscribers = _subscribers.ToArray();
            _dispatching = true;
            try
            {
                foreach (var worldEvent in events)
                {
                    foreach (var subscriber in subscribers)
                    {
                        if (!subscriber.IsActive)
                        {
                            continue;
                        }

                        try
                        {
                            subscriber.Deliver(worldEvent);
                        }
                        catch (Exception e)
                        {
                            _faults.Add(e);
                        }
                    }
                }
            }
            finally
            {
                _dispatching = false;
            }
        }

        private void ThrowIfProcessing(string operation)
        {
            if (_inBoundary || _dispatching)
            {
                throw new InvalidOperationException($"{operation} called while the simulation is processing (not re-entrant).");
            }
        }

        private sealed class Subscription : IDisposable
        {
            private SimulationCoordinator _owner;
            private readonly Action<WorldEvent> _onEvent;

            public Subscription(SimulationCoordinator owner, Action<WorldEvent> onEvent)
            {
                _owner = owner;
                _onEvent = onEvent;
            }

            public bool IsActive => _owner != null;

            public void Deliver(WorldEvent worldEvent) => _onEvent(worldEvent);

            public void Dispose()
            {
                _owner?._subscribers.Remove(this);
                _owner = null;
            }
        }
    }
}
