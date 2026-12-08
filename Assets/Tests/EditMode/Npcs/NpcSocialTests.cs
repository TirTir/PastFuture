using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Npcs;
using PastFuture.Application.Persistence;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Npcs
{
    // ADR-595. Handover ID 없음. Shared unchanged with headless NUnit.
    public sealed class NpcSocialTests
    {
        private static readonly SessionId FixedSession=new SessionId(new Guid("55555555-0000-0000-0000-000000000001"));
        private static readonly EntityId A=NpcRoutineTestContent.FirstNpc,B=NpcRoutineTestContent.SecondNpc,Player=NpcRoutineTestContent.Player;
        private readonly ScheduledEventPayloadCodecs _codec=ScheduledEventPayloadCodecs.CreateDefault();
        private string _folder;
        [SetUp]public void SetUp()=>_folder=Path.Combine(Path.GetTempPath(),"PastFutureNpcSocial",Guid.NewGuid().ToString("N"));
        [TearDown]public void TearDown(){if(Directory.Exists(_folder))Directory.Delete(_folder,true);}
        private static SessionRuntime Create(int responderTrust=70,int requesterTrust=50,int routineUtility=50)
        {var session=new SessionRuntime(FixedSession,NpcSocialTestContent.CreateSession(responderTrust,requesterTrust,routineUtility:routineUtility));session.StartFirstLoop().Simulation.SetTimeScale(1);return session;}
        private static NpcSocialReader Own(SessionRuntime session,EntityId actor)=>session.ActiveLoop.World.NpcSocial.ForObserver(actor);
        private static NpcGoalState Goal(SessionRuntime session)=>Own(session,A).Goals.Single();
        private static KnowledgeAgent Agent(SessionRuntime session,EntityId actor)=>session.ActiveLoop.Knowledge.ForActor(actor);
        private static CommandReceipt Execute(SessionRuntime session,CommandSubmission command,bool success=true)
        {
            Assert.That(command.Status,Is.EqualTo(CommandSubmissionStatus.Queued));session.ActiveLoop.Simulation.Tick(0);
            Assert.That(session.ActiveLoop.Simulation.TryGetReceipt(command.Id,out var receipt),Is.True);
            if(success)Assert.That(receipt.Status,Is.EqualTo(CommandResultStatus.Completed),receipt.ToString());return receipt;
        }
        private byte[] World(SessionRuntime session)=>SaveJson.ToBytes(WorldSnapshot.Capture(session.ActiveLoop.World,_codec));
        private byte[] Session(SessionRuntime session)=>SaveJson.ToBytes(SessionSnapshots.Capture(session,_codec));
        private static Exception Failure(Action action){try{action();return null;}catch(Exception e){return e;}}

        [Test]
        public void AutonomousGoals_WithTrustedPeer_ExchangeInformationAndRecordDirectionalExperience()
        {
            using var session=Create();session.ActiveLoop.Simulation.Tick(35);
            Assert.That(Goal(session).Status,Is.EqualTo(NpcGoalStatus.Completed));
            Assert.That(Goal(session).ChangedAt.Milliseconds,Is.EqualTo(22000));
            Assert.That(Agent(session,A).Reader.GetClaims(NpcSocialTestContent.Information).Single().Verification,Is.EqualTo(KnowledgeVerification.Reported));
            Assert.That((Own(session,A).TrustIn(B),Own(session,B).TrustIn(A)),Is.EqualTo((55,70)));
            Assert.That(Own(session,A).Memories.Single().Kind,Is.EqualTo(NpcMemoryKind.InformationReceived));
            Assert.That(Own(session,B).Memories.Select(m=>m.Kind),Is.EqualTo(new[]{NpcMemoryKind.MessageRead,NpcMemoryKind.InformationShared}));
            var data=SessionSnapshots.Capture(session,_codec).ActiveLoop.World;
            Assert.That(data.Communication.Messages.Length,Is.EqualTo(2));
            Assert.That(data.Communication.Messages[1].ReplyToMessageId,Is.EqualTo(data.Communication.Messages[0].Id));
            Assert.That(data.NpcSocial.Responses.Single().Outcome,Is.EqualTo((int)NpcResponseOutcome.Sent));
            var before=World(session);session.ActiveLoop.Simulation.Tick(20);Assert.That(World(session),Is.EqualTo(before),"Completed goals/disclosures must not repeat.");
        }

        [Test]
        public void Disclosure_WithLowTrust_WithholdsInformationUntilTheGoalTimesOut()
        {
            using var session=Create(10);session.ActiveLoop.Simulation.Tick(50);
            Assert.That(Goal(session).Status,Is.EqualTo(NpcGoalStatus.Failed));
            Assert.That(Agent(session,A).Reader.Knows(NpcSocialTestContent.Information),Is.False);
            Assert.That(Own(session,B).Memories.Single().Kind,Is.EqualTo(NpcMemoryKind.MessageRead));
            Assert.That(Own(session,A).TrustIn(B),Is.EqualTo(50));
            Assert.That(Own(session,B).TrustIn(A),Is.EqualTo(10));
            Assert.That(SessionSnapshots.Capture(session,_codec).ActiveLoop.World.NpcSocial.Responses,Is.Empty);
        }

        [TestCase(99,100)]
        [TestCase(100,100)]
        [TestCase(0,5)]
        public void TrustReward_AfterAnExperiencedReply_IsBoundedAndDirectional(int initial,int expected)
        {
            using var session=Create(requesterTrust:initial);session.ActiveLoop.Simulation.Tick(35);
            Assert.That(Own(session,A).TrustIn(B),Is.EqualTo(expected));Assert.That(Own(session,B).TrustIn(A),Is.EqualTo(70));
            using var restored=SessionSnapshots.Restore(SessionSnapshots.Capture(session,_codec),session.Definition,_codec);
            Assert.That(Own(restored,A).TrustIn(B),Is.EqualTo(expected));
        }

        [Test]
        public void Utility_WhenRoutineScoresHigher_DefersSharingUntilTheCommittedRoutineFinishes()
        {
            using var session=Create(routineUtility:90);session.ActiveLoop.Simulation.Tick(20);
            Assert.That(SessionSnapshots.Capture(session,_codec).ActiveLoop.World.NpcSocial.Responses,Is.Empty);
            Assert.That(session.ActiveLoop.World.Npcs.TryGet(B,out var state),Is.True);
            Assert.That(state.StartedAt.Milliseconds,Is.EqualTo(18000));
            session.ActiveLoop.Simulation.Tick(15);
            Assert.That(Goal(session).Status,Is.EqualTo(NpcGoalStatus.Completed));
            Assert.That(Goal(session).ChangedAt.Milliseconds,Is.GreaterThan(22000));
        }

        [Test]
        public void IncomingMessage_WhileAnActionIsCommitted_IsReadOnlyAfterCompletion()
        {
            using var session=Create();var key=new KnowledgeKey("Test.Unread.Private");var player=Agent(session,Player);
            Execute(session,player.Assert(key,"private",KnowledgeTemporalScope.CurrentLoop,0));
            Execute(session,player.Send(A,player.Reader.GetClaims(key).Single(),new GameDuration(4500)));
            session.ActiveLoop.Simulation.Tick(9);
            Assert.That(Agent(session,A).Inbox.Messages.Single().Status,Is.EqualTo(MessageStatus.Delivered));
            Assert.That(Agent(session,A).Reader.Knows(key),Is.False);
            Assert.That(Own(session,A).Memories,Is.Empty);
            session.ActiveLoop.Simulation.Tick(2);
            Assert.That(Agent(session,A).Reader.Knows(key),Is.True);
            Assert.That(Own(session,A).Memories.Single().Time.Milliseconds,Is.EqualTo(11000));
        }

        [Test]
        public void Reply_BeforeTheRequesterReadsIt_DoesNotCompleteTheGoalOrRaiseTrust()
        {
            using var session=Create();session.ActiveLoop.Simulation.Tick(19);
            Assert.That(Agent(session,A).Inbox.Messages.Single().Status,Is.EqualTo(MessageStatus.Delivered));
            Assert.That(Goal(session).Status,Is.EqualTo(NpcGoalStatus.RequestSent));
            Assert.That(Own(session,A).TrustIn(B),Is.EqualTo(50));
            Assert.That(Own(session,A).Memories,Is.Empty);
            session.ActiveLoop.Simulation.Tick(3);
            Assert.That(Goal(session).Status,Is.EqualTo(NpcGoalStatus.Completed));
            Assert.That(Own(session,A).TrustIn(B),Is.EqualTo(55));
        }

        [Test]
        public void RepeatedOrUnthreadedMessages_AfterGoalCompletion_DoNotRepeatTheTrustReward()
        {
            using var session=Create();session.ActiveLoop.Simulation.Tick(35);var a=Agent(session,A);var b=Agent(session,B);
            Execute(session,a.Read(a.Inbox.Messages.Single()));
            Assert.That(Own(session,A).Memories.Count,Is.EqualTo(1));
            Execute(session,b.Send(A,b.Reader.GetClaims(NpcSocialTestContent.Information).First(),GameDuration.FromSeconds(1)));
            session.ActiveLoop.Simulation.Tick(4);
            Assert.That(Own(session,A).TrustIn(B),Is.EqualTo(55));
            Assert.That(Own(session,A).Memories.Count(m=>m.Kind==NpcMemoryKind.InformationReceived),Is.EqualTo(1));
            Assert.That(Own(session,A).Memories.Last().Kind,Is.EqualTo(NpcMemoryKind.MessageRead));
            Assert.That(Own(session,Player).Memories,Is.Empty);
            Assert.That(Own(session,Player).Goals,Is.Empty);
        }

        [Test]
        public void UnthreadedInformation_BeforeTheActualReply_DoesNotCompleteTheCooperationGoal()
        {
            using var session=Create();session.ActiveLoop.Simulation.Tick(14);var b=Agent(session,B);
            Execute(session,b.Send(A,b.Reader.GetClaims(NpcSocialTestContent.Information).Single(),GameDuration.FromSeconds(1)));
            session.ActiveLoop.Simulation.Tick(8);
            Assert.That(Agent(session,A).Reader.Knows(NpcSocialTestContent.Information),Is.True,"Information may be acquired without being the requested reply.");
            Assert.That(Goal(session).Status,Is.EqualTo(NpcGoalStatus.RequestSent));
            Assert.That(Own(session,A).TrustIn(B),Is.EqualTo(50));
            session.ActiveLoop.Simulation.Tick(2);
            Assert.That(Goal(session).Status,Is.EqualTo(NpcGoalStatus.Completed));
            Assert.That(Own(session,A).TrustIn(B),Is.EqualTo(55));
        }

        [TestCase(8)]
        [TestCase(14)]
        [TestCase(16)]
        [TestCase(18)]
        [TestCase(22)]
        [TestCase(35)]
        public void FileSaveLoad_AtDecisionAndExperienceBoundaries_ContinuesTheSameFuture(int seconds)
        {
            using var session=Create();session.ActiveLoop.Simulation.Tick(seconds);
            Assert.That(session.IsAtSafePoint,Is.True);
            var store=new FileSessionSaveStore(_folder,FixedSession);
            Assert.That(store.Commit(SessionSnapshots.Capture(session,_codec),SaveReasons.Manual,0).IsCommitted,Is.True);
            var saved=store.LoadCurrent();Assert.That(saved.Status,Is.EqualTo(SaveLoadStatus.Loaded));
            using var loaded=SessionSnapshots.Restore(saved.Snapshot,session.Definition,_codec);
            Assert.That(World(loaded),Is.EqualTo(World(session)));
            session.ActiveLoop.Simulation.Tick(40);loaded.ActiveLoop.Simulation.Tick(40);
            Assert.That(World(loaded),Is.EqualTo(World(session)));
            Assert.That(Goal(loaded).Status,Is.EqualTo(NpcGoalStatus.Completed));
            Assert.That(Own(loaded,A).TrustIn(B),Is.EqualTo(55));
        }

        [Test]
        public void FrameSplitting_WithAutonomousDecisions_ProducesTheSameStateAndExperiences()
        {
            using var whole=Create();using var split=Create();whole.ActiveLoop.Simulation.Tick(35);
            for(var i=0;i<140;i++){split.ActiveLoop.Simulation.Tick(0.25);split.ActiveLoop.Simulation.Tick(0);}
            Assert.That(World(split),Is.EqualTo(World(whole)));
        }

        [Test]
        public void Prediction_WithActiveGoals_UsesTheSameRulesWithoutLeakingPrivateState()
        {
            using var session=Create();session.ActiveLoop.Simulation.Tick(8);var before=Session(session);var count=session.ActiveLoop.Simulation.BoundaryCount;
            var prediction=new PredictionSandbox(_codec).Predict(session,GameDuration.FromSeconds(30));
            Assert.That(prediction.Status,Is.EqualTo(PredictionStatus.Completed),prediction.Fault);
            Assert.That(prediction.Observations,Is.Empty);Assert.That(Session(session),Is.EqualTo(before));
            session.ActiveLoop.Simulation.Tick(30);
            Assert.That(prediction.Boundaries,Is.EqualTo(session.ActiveLoop.Simulation.BoundaryCount-count));
            Assert.That(Goal(session).Status,Is.EqualTo(NpcGoalStatus.Completed));
        }

        [Test]
        public void Restart_AfterRelationshipsChange_RecreatesNpcGoalsMemoryAndInitialTrust()
        {
            using var session=Create();session.ActiveLoop.Simulation.Tick(35);var old=session.ActiveLoop;
            Execute(session,old.Termination.Restart(Player));Assert.That(session.AdvanceToNextLoop().Succeeded,Is.True);
            Assert.That(Goal(session).Status,Is.EqualTo(NpcGoalStatus.Pending));
            Assert.That(Own(session,A).Memories,Is.Empty);Assert.That(Own(session,B).Memories,Is.Empty);
            Assert.That((Own(session,A).TrustIn(B),Own(session,B).TrustIn(A)),Is.EqualTo((50,70)));
            Assert.That(old.Simulation.RegistrationCount,Is.Zero);
            Assert.That(old.Simulation.Submit(CommandSource.Npc,A,new NpcSocialDecisionCommand(new NpcDecisionPlan(NpcSocialAction.Request,NpcSocialTestContent.GoalId))).Rejection,Is.EqualTo(CommandRejection.LoopNotActive));
        }

        [Test]
        public void Death_WhileAResponseIsPending_AbandonsOwnGoalsAndRecordsOnlyUnavailableSending()
        {
            using var session=Create();session.ActiveLoop.Simulation.Tick(17);
            Execute(session,session.ActiveLoop.Termination.DebugKill(A));session.ActiveLoop.Simulation.Tick(18);
            Assert.That(Goal(session).Status,Is.EqualTo(NpcGoalStatus.Abandoned));
            Assert.That(Own(session,A).TrustIn(B),Is.EqualTo(50));
            Assert.That(Own(session,B).Memories.Last().Kind,Is.EqualTo(NpcMemoryKind.ShareUnavailable));
            Assert.That(SessionSnapshots.Capture(session,_codec).ActiveLoop.World.Communication.Messages.Length,Is.EqualTo(1));
        }

        [Test]
        public void Request_WithoutKnownPeerAvailability_IsAttemptedAndFailsWithoutLearningADeath()
        {
            using var session=Create();session.ActiveLoop.Simulation.Tick(8);Execute(session,session.ActiveLoop.Termination.DebugKill(B));session.ActiveLoop.Simulation.Tick(27);
            Assert.That(Goal(session).Status,Is.EqualTo(NpcGoalStatus.Failed));
            Assert.That(Goal(session).ChangedAt.Milliseconds,Is.EqualTo(14000),"Decision must not consult a hidden peer death before attempting the request.");
            Assert.That(Own(session,A).Memories,Is.Empty);
            Assert.That(Agent(session,A).Reader.Knows(NpcSocialTestContent.Information),Is.False);
        }

        [Test]
        public void LateDecision_WhenTheActorStartsAnotherAction_IsRejectedBeforeSharing()
        {
            using var session=Create();var simulation=session.ActiveLoop.Simulation;simulation.Tick(17);
            Execute(session,simulation.Submit(CommandSource.Npc,B,new NpcBeginStepCommand(1)));
            simulation.Tick(1);
            Assert.That(SessionSnapshots.Capture(session,_codec).ActiveLoop.World.NpcSocial.Responses,Is.Empty);
            Assert.That(Own(session,B).Memories.Count,Is.EqualTo(1));
        }

        [Test]
        public void SocialCommand_FromThePlayerSource_CannotDriveAnNpc()
        {
            using var session=Create();var before=World(session);
            var receipt=Execute(session,session.ActiveLoop.Simulation.Submit(CommandSource.Player,A,new NpcSocialDecisionCommand(new NpcDecisionPlan(NpcSocialAction.Request,NpcSocialTestContent.GoalId))),false);
            Assert.That(receipt.Rejection,Is.EqualTo(CommandRejection.SourceNotAllowed));Assert.That(World(session),Is.EqualTo(before));
        }

        [Test]
        public void Experience_WhenItsTransactionRollsBack_RestoresMemoryGoalTrustAndAllocators()
        {
            using var session=Create();session.ActiveLoop.Simulation.Tick(21);var simulation=session.ActiveLoop.Simulation;var before=World(session);
            var message=Agent(session,A).Inbox.Messages.Single();
            var result=simulation.Commit(simulation.BeginChange().Add(CommunicationOperations.Read(A,message.Id))
                .Add(KnowledgeOperations.Learn(new EntityId(900999),new KnowledgeKey("Test.Invalid"),KnowledgeChannel.Observation,KnowledgeClassification.LoopSpecific)).Build());
            Assert.That(result.Violation,Is.EqualTo(WorldRuleViolation.InvalidActor));Assert.That(World(session),Is.EqualTo(before));
        }

        [TestCase("missing")]
        [TestCase("profile")]
        [TestCase("cooldown")]
        [TestCase("goalDefinition")]
        [TestCase("goalMessage")]
        [TestCase("memorySource")]
        [TestCase("memoryOwner")]
        [TestCase("duplicateMemory")]
        [TestCase("trust")]
        [TestCase("missingSeed")]
        [TestCase("rule")]
        [TestCase("reply")]
        [TestCase("responseMemory")]
        [TestCase("duplicateShareMemory")]
        public void Restore_WithCorruptDecisionMemoryOrRelationship_RejectsTheSnapshot(string kind)
        {
            using var session=Create();session.ActiveLoop.Simulation.Tick(35);var data=SessionSnapshots.Capture(session,_codec);var social=data.ActiveLoop.World.NpcSocial;
            switch(kind)
            {
                case "missing":data.ActiveLoop.World.NpcSocial=null;break;
                case "profile":social.Minds[0].Profile="Test.Other";break;
                case "cooldown":social.Minds[0].NextDecision++;break;
                case "goalDefinition":social.Goals[0].TrustReward++;break;
                case "goalMessage":social.Goals[0].CompletionMessage=999;break;
                case "memorySource":social.Memories[0].Message=999;break;
                case "memoryOwner":social.Memories[0].Owner=Player.Value;break;
                case "duplicateMemory":social.Memories=new[]{social.Memories[0],social.Memories[0]};break;
                case "trust":social.Relationships[0].Trust++;break;
                case "missingSeed":social.Relationships=social.Relationships.Where(r=>r.Owner!=B.Value).ToArray();break;
                case "rule":social.Responses[0].Rule="Test.UnknownRule";break;
                case "reply":data.ActiveLoop.World.Communication.Messages[1].ReplyToMessageId=0;break;
                case "responseMemory":social.Memories=social.Memories.Where(m=>m.Kind!=(int)NpcMemoryKind.InformationShared).ToArray();break;
                case "duplicateShareMemory":
                    var source=social.Memories.Single(m=>m.Kind==(int)NpcMemoryKind.InformationShared);
                    social.Memories=social.Memories.Concat(new[]{new NpcMemoryData{Id=social.NextMemoryId++,Owner=source.Owner,Counterpart=source.Counterpart,Kind=source.Kind,
                        Message=source.Message,Claim=source.Claim,Goal=source.Goal,Time=source.Time}}).ToArray();break;
            }
            Assert.That(Failure(()=>SessionSnapshots.Restore(data,session.Definition,_codec)),Is.TypeOf<SnapshotException>());
        }
    }
}
