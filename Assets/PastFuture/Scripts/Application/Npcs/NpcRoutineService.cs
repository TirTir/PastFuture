using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Npcs
{
    public sealed class NpcBeginStepCommand : ICommandPayload, IEquatable<NpcBeginStepCommand>
    {
        public const string TypeName = "Npc.BeginRoutineStep";
        public NpcBeginStepCommand(int stepIndex) => StepIndex = stepIndex;
        public int StepIndex { get; }
        public string CommandType => TypeName;
        public bool Equals(NpcBeginStepCommand other) => other != null && other.StepIndex == StepIndex;
        public override bool Equals(object obj) => Equals(obj as NpcBeginStepCommand);
        public override int GetHashCode() => StepIndex;
    }

    /// <summary>Finite routine executor owned by LoopRuntime, also used unchanged in prediction (ADR-593).</summary>
    public sealed class NpcRoutineService : INpcSimulationWork, ICommandHandler
    {
        private readonly SimulationCoordinator _simulation;
        private readonly SortedDictionary<EntityId, NpcRoutineDefinition> _definitions = new SortedDictionary<EntityId, NpcRoutineDefinition>();
        private readonly Dictionary<EntityId, CommandId> _pending = new Dictionary<EntityId, CommandId>();
        private readonly NpcSocialDecisionService _social;
        private readonly PastFuture.Domain.Spatial.CityDefinition _city;

        /// <param name="city">When given, routine walks follow its routes through the portals (ADR-630); otherwise they are straight.</param>
        public NpcRoutineService(SimulationCoordinator simulation, IReadOnlyList<NpcRoutineDefinition> definitions, NpcSocialDecisionService social = null,
            PastFuture.Domain.Spatial.CityDefinition city = null)
        {
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            _social = social;
            _city = city;
            foreach (var definition in definitions ?? throw new ArgumentNullException(nameof(definitions))) _definitions.Add(definition.Actor, definition);
            ValidateState();
            if (_definitions.Count == 0) return;
            simulation.RegisterHandler(NpcBeginStepCommand.TypeName, this);
            simulation.RegisterNpcWork(this);
        }

        private void ValidateState()
        {
            if (_simulation.World.Npcs.Count != _definitions.Count) throw new ArgumentException("Saved NPCs differ from their definitions.");
            foreach (var definition in _definitions.Values)
            {
                if (!_simulation.World.Npcs.TryGet(definition.Actor, out var state) || state.Routine != definition.Id || state.StepCount != definition.Steps.Count)
                    throw new ArgumentException($"NPC {definition.Actor} has another routine.");
                if (state.Status == NpcRoutineStatus.Interrupted || state.Status == NpcRoutineStatus.Transporting || state.Status == NpcRoutineStatus.Treating
                    || state.Status == NpcRoutineStatus.Responding) continue; // ADR-632: a dispatch is checked by the crime service
                var expectedOrigin = state.StepIndex == 0 ? definition.InitialPosition : definition.Steps[state.StepIndex - 1].Destination;
                if(_simulation.World.Care.TryGetOverride(state.Actor,out var schedule)&&schedule.Step==state.StepIndex)expectedOrigin=schedule.Origin;
                if (state.HasRoutineAction)
                {
                    var step = EffectiveStep(state.Actor,state.StepIndex);
                    if (!state.Destination.Equals(step.Destination) || state.StartedAt < step.NotBefore
                        || state.EndsAt - state.StartedAt != (state.Status == NpcRoutineStatus.Moving ? step.TravelTime : step.ActivityTime))
                        throw new ArgumentException($"NPC {definition.Actor} has an inconsistent action.");
                    if (state.Status == NpcRoutineStatus.Acting) expectedOrigin = step.Destination;
                    if (state.Status == NpcRoutineStatus.Moving && !SameCorners(state.Via, Corners(state.Origin, state.Destination)))
                        throw new ArgumentException($"NPC {definition.Actor} walks another way than the city's route.");
                }
                if (!state.Origin.Equals(expectedOrigin)) throw new ArgumentException($"NPC {definition.Actor} is on another route.");
            }
        }

        /// <summary>
        /// The corners of the walk from <paramref name="from"/> to <paramref name="to"/>: the portals of the city's shortest
        /// route (ADR-630). None without a city, inside one site, or when an end lies outside every site (a walk resumed from
        /// a place the routine never names, such as after care): that walk stays straight.
        /// </summary>
        public IReadOnlyList<PastFuture.Domain.Spatial.WorldPosition> Corners(PastFuture.Domain.Spatial.WorldPosition from, PastFuture.Domain.Spatial.WorldPosition to) =>
            _city != null && _city.TryFindWalkingRoute(from, to, out var route) ? route.Waypoints : Array.Empty<PastFuture.Domain.Spatial.WorldPosition>();

        private static bool SameCorners(IReadOnlyList<PastFuture.Domain.Spatial.WorldPosition> a, IReadOnlyList<PastFuture.Domain.Spatial.WorldPosition> b)
        {
            if (a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++) if (!a[i].Equals(b[i])) return false;
            return true;
        }

        private NpcRoutineStep EffectiveStep(EntityId actor,int index)
        {
            var step=_definitions[actor].Steps[index];
            if(_simulation.World.Care.TryGetOverride(actor,out var schedule)&&schedule.Step==index)
                return new NpcRoutineStep(step.Activity,step.NotBefore,step.Destination,schedule.Travel,step.ActivityTime);
            return step;
        }
        private bool RoutineAvailable(NpcState state,GameTime time)=>state.Status==NpcRoutineStatus.Waiting&&_definitions[state.Actor].Steps[state.StepIndex].NotBefore<=time;
        private bool NeedsDecision(NpcState state,GameTime time)
        {
            if(_simulation.World.Health.IsDead(state.Actor)||_simulation.World.Health.IsIncapacitated(state.Actor)||(_pending.TryGetValue(state.Actor,out var id)&&_simulation.IsPending(id)))return false;
            return _social!=null&&_social.HasProfile(state.Actor)?_social.Select(state.Actor,time,RoutineAvailable(state,time))!=null:RoutineAvailable(state,time);
        }

        public GameTime? NextBoundaryAfter(GameTime time)
        {
            GameTime? next = null;
            foreach (var state in _simulation.World.Npcs.GetAll())
            {
                if (_simulation.World.Health.IsDead(state.Actor) || state.Status == NpcRoutineStatus.Interrupted || state.Status == NpcRoutineStatus.Transporting || state.Status == NpcRoutineStatus.Treating
                    || state.Status == NpcRoutineStatus.Responding) continue;
                if(state.Status!=NpcRoutineStatus.Completed)
                {
                    var due=state.HasActiveAction?state.EndsAt:_definitions[state.Actor].Steps[state.StepIndex].NotBefore;
                    if(due>time&&(!next.HasValue||due<next.Value))next=due;
                }
                var socialDue=_social?.NextBoundaryAfter(state.Actor,time);
                if(socialDue.HasValue&&(!next.HasValue||socialDue.Value<next.Value))next=socialDue;
            }
            return next;
        }

        public bool HasActionCompletions(GameTime time)
        {
            foreach (var state in _simulation.World.Npcs.GetAll()) if (state.HasRoutineAction && state.EndsAt <= time) return true;
            return false;
        }

        public void CompleteActions(NpcActionContext context)
        {
            var change = context.BeginChange();
            foreach (var state in _simulation.World.Npcs.GetAll())
            {
                if (state.HasRoutineAction && state.EndsAt <= context.Now)
                    change.Add(NpcOperations.CompleteAction(state.Actor, state.StepIndex, state.Status, _definitions[state.Actor].Steps[state.StepIndex].ActivityTime));
            }
            var result = context.Commit(change.Build());
            if (!result.IsCommitted) throw new InvalidOperationException($"NPC completion failed: {result}.");
        }

        public bool HasDecisions(GameTime time)
        {
            foreach (var state in _simulation.World.Npcs.GetAll()) if (NeedsDecision(state, time)) return true;
            return false;
        }

        public void Decide(GameTime time)
        {
            if (_simulation.CurrentPhase != SimulationPhase.NpcDecisions) throw new InvalidOperationException("NPC decisions run only in phase 5.");
            foreach (var state in _simulation.World.Npcs.GetAll())
            {
                if (!NeedsDecision(state, time)) continue;
                var id = _simulation.IssueCommandId();
                var plan=_social!=null&&_social.HasProfile(state.Actor)?_social.Select(state.Actor,time,RoutineAvailable(state,time)):null;
                ICommandPayload payload=plan!=null&&plan.Action!=NpcSocialAction.Routine?(ICommandPayload)new NpcSocialDecisionCommand(plan):new NpcBeginStepCommand(state.StepIndex);
                _simulation.Submit(id, CommandSource.Npc, state.Actor,payload);
                _pending[state.Actor] = id;
            }
        }

        public CommandHandlerResult Handle(CommandContext context)
        {
            if (!(context.Command.Payload is NpcBeginStepCommand command)) return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            if (context.Command.Source != CommandSource.Npc) return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if (!_definitions.TryGetValue(context.Command.Actor, out var definition) || command.StepIndex < 0 || command.StepIndex >= definition.Steps.Count)
                return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            var effective=EffectiveStep(context.Command.Actor,command.StepIndex);
            var via=_simulation.World.Npcs.TryGet(context.Command.Actor,out var walker)?Corners(walker.Origin,effective.Destination):null;
            var change=context.BeginChange().Add(NpcOperations.BeginStep(context.Command.Actor,command.StepIndex,effective,via));
            if(definition.Social!=null)change.Add(NpcSocialOperations.RecordRoutine(context.Command.Actor,definition.Social));
            return CommandHandlerResult.FromCommit(context.Commit(change.Build()));
        }
    }
}
