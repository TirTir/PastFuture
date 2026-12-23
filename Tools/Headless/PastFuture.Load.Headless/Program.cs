using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Time;
using PastFuture.Infrastructure.Persistence;
using PastFuture.Tests.EditMode.City;

namespace PastFuture.Load.Headless
{
    /// <summary>
    /// Logic-only load numbers (ADR-636): <c>scale N [unpaid] [seconds]</c>, <c>long N days</c>, <c>main days</c>, <c>resets count</c>.
    /// One heartbeat is one game second; at the 20x clock the game runs 20 of them per real second. No Unity, physics or rendering.
    /// </summary>
    internal static class Program
    {
        private static readonly ScheduledEventPayloadCodecs Codecs = ScheduledEventPayloadCodecs.CreateDefault();

        private static int Main(string[] args)
        {
            var folder = Path.Combine(Path.GetTempPath(), "PastFutureLoad", Guid.NewGuid().ToString("N"));
            try
            {
                switch (args.Length > 0 ? args[0] : "")
                {
                    case "scale": Scale(int.Parse(args[1]), !args.Contains("unpaid"), int.TryParse(args[^1], out var s) && args.Length > 2 ? s : 45, folder); return 0;
                    case "long": Long(LoadCity.Create(int.Parse(args[1]), int.Parse(args[2])), int.Parse(args[2]), "load" + args[1], folder); return 0;
                    case "main": Long(MainScenarioContent.CreateSessionDefinition(), int.Parse(args[1]), "main", folder); return 0;
                    case "resets": Resets(int.Parse(args[1]), folder); return 0;
                    default: Console.Error.WriteLine("scale N [unpaid] [seconds] | long N days | main days | resets count"); return 2;
                }
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static SessionRuntime Start(SessionDefinition definition)
        {
            var session = SessionRuntime.CreateNew(definition);
            session.StartFirstLoop();
            Choose(session);
            return session;
        }

        private static void Choose(SessionRuntime session)
        {
            var loop = session.ActiveLoop;
            loop.Simulation.SetTimeScale(1);
            loop.Abilities.Select(loop.Protagonist, new EntityId(109));
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(0);
            if (loop.Simulation.Clock.IsHeld) throw new InvalidOperationException("The clock did not start.");
        }

        /// <summary>Heartbeats until <paramref name="until"/>, one per Tick, or until the wall clock runs out.</summary>
        private static bool Beat(LoopRuntime loop, GameTime until, Stopwatch wall, double seconds, List<long> ticks)
        {
            while (loop.Simulation.Now < until)
            {
                if (loop.Simulation.IsFinal) throw new InvalidOperationException("The loop ended at " + loop.Simulation.Now);
                if (wall.Elapsed.TotalSeconds > seconds) return false;
                var t = Stopwatch.GetTimestamp();
                loop.Simulation.Tick(1);
                ticks.Add(Stopwatch.GetTimestamp() - t);
            }

            return true;
        }

        private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        private static string Spread(List<long> ticks)
        {
            if (ticks.Count == 0) return "beats=0";
            ticks.Sort();
            double At(double q) => Ms(ticks[Math.Min(ticks.Count - 1, (int)(ticks.Count * q))]);
            return $"beats={ticks.Count} p50={At(.5):F4} p95={At(.95):F4} p99={At(.99):F4} max={Ms(ticks[^1]):F2} ms";
        }

        /// <summary>Median of five saves and loads through the real file store, after one to warm up; and the size of the generation's files.</summary>
        private static string SaveCost(SessionRuntime session, string folder)
        {
            for (var i = 0; i < 10 && !session.IsAtSafePoint; i++) session.ActiveLoop.Simulation.Tick(1);
            var (capture, save, load) = (new List<double>(), new List<double>(), new List<double>());
            long world = 0;
            for (var i = 0; i < 6; i++)
            {
                var store = new FileSessionSaveStore(Path.Combine(folder, Guid.NewGuid().ToString("N")), session.Id);
                var watch = Stopwatch.StartNew();
                var data = WorldSnapshot.Capture(session.ActiveLoop.World, Codecs);
                var c = watch.Elapsed.TotalMilliseconds;
                world = SaveJson.ToBytes(data).LongLength;
                watch.Restart();
                var attempt = new SessionSaveService(store, Codecs).Save(session, SaveReasons.Manual);
                var s = watch.Elapsed.TotalMilliseconds;
                if (!attempt.IsSaved) return "save=" + attempt;
                watch.Restart();
                var loaded = SessionSaveService.Load(store, session.Definition, Codecs);
                var l = watch.Elapsed.TotalMilliseconds;
                if (!loaded.Succeeded) return "load=" + loaded;
                loaded.Session.Dispose();
                if (i == 0) continue;
                capture.Add(c); save.Add(s); load.Add(l);
            }

            double Median(List<double> v) { v.Sort(); return v[v.Count / 2]; }
            return $"world={world / 1024.0:F0}KB capture={Median(capture):F1} save={Median(save):F1} load={Median(load):F1} ms";
        }

        private static string Heap()
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            return $"heap={GC.GetTotalMemory(true) / 1048576.0:F1}MB";
        }

        private static void Scale(int workers, bool employed, int seconds, string folder)
        {
            var name = $"scale npc={workers + 2} {(employed ? "employed" : "unpaid")}";
            var watch = Stopwatch.StartNew();
            var definition = LoadCity.Create(workers, 3, employed);
            var session = Start(definition);
            Console.WriteLine($"{name} setup={watch.Elapsed.TotalMilliseconds:F0}ms {Heap()}");
            var wall = Stopwatch.StartNew();
            for (var hour = 7; hour < 10; hour++)
            {
                var ticks = new List<long>(3600);
                var before = GC.GetAllocatedBytesForCurrentThread();
                var done = Beat(session.ActiveLoop, GameTime.At(1, hour + 1, 0), wall, seconds, ticks);
                var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Console.WriteLine($"{name} {hour:00}h {Spread(ticks)} alloc/beat={bytes / Math.Max(1, ticks.Count)}B{(done ? "" : " STOPPED at " + session.ActiveLoop.Simulation.Now)}");
                if (!done) break;
            }

            Console.WriteLine($"{name} {SaveCost(session, folder)} {Heap()}");
            GC.KeepAlive(session);
        }

        private static void Long(SessionDefinition definition, int days, string name, string folder)
        {
            var session = Start(definition);
            var wall = Stopwatch.StartNew();
            for (var day = 1; day <= days; day++)
            {
                var ticks = new List<long>(86400);
                Beat(session.ActiveLoop, GameTime.At(day, 21, 0), wall, double.MaxValue, ticks);
                if (day != 1 && day != 7 && day != 10 && day != 30 && day != 60 && day != days) continue;
                var spread = Spread(ticks);
                ticks = null;
                var world = session.ActiveLoop.World;
                var problems = WorldSnapshot.Validate(world).Count;
                var kept = world.Commerce.Accounts.Sum(a => world.Commerce.BalanceOf(a.Id)) == world.Commerce.Accounts.Sum(a => a.Opening);
                Console.WriteLine($"{name} Day {day} {spread} transactions={world.Commerce.Transactions.Count} schedule={world.Schedule.Count} "
                    + $"receipts={session.ActiveLoop.Simulation.ReceiptCount} {SaveCost(session, folder)} {Heap()} problems={problems} moneyKept={kept}");
            }

            Console.WriteLine($"{name} wall={wall.Elapsed.TotalSeconds:F1}s");
        }

        /// <summary>Main played to Day 1 12:00, ended and started again, with both transition saves each time.</summary>
        private static void Resets(int count, string folder)
        {
            var session = Start(MainScenarioContent.CreateSessionDefinition());
            var store = new FileSessionSaveStore(folder, session.Id);
            var saves = new SessionSaveService(store, Codecs);
            var old = new List<WeakReference>();
            var transitions = new List<double>();
            for (var i = 1; i <= count; i++)
            {
                PlayAndEnd(session, saves, old, transitions);
                if (i != 1 && i != 10 && i != 25 && i != 50 && i != count) continue;
                var heap = Heap();
                var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
                var recent = transitions.Skip(Math.Max(0, transitions.Count - 10)).OrderBy(x => x).ToArray();
                Console.WriteLine($"resets {i} loop={session.ActiveLoop.Id} {heap} oldLoopsAlive={old.Count(w => w.IsAlive)} transition={recent[recent.Length / 2]:F1}ms "
                    + $"max={transitions.Max():F1}ms files={files.Length} disk={files.Sum(f => new FileInfo(f).Length) / 1024.0:F0}KB archive={session.Archive.Count}");
            }
        }

        // Its own frame, so no local keeps the ended loop alive.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void PlayAndEnd(SessionRuntime session, SessionSaveService saves, List<WeakReference> old, List<double> transitions)
        {
            var loop = session.ActiveLoop;
            while (loop.Simulation.Now < GameTime.At(1, 12, 0)) loop.Simulation.Tick(60);
            loop.Termination.DebugKill(loop.Protagonist);
            loop.Simulation.Tick(0);
            old.Add(new WeakReference(loop));
            var watch = Stopwatch.StartNew();
            var result = saves.AdvanceToNextLoop(session);
            transitions.Add(watch.Elapsed.TotalMilliseconds);
            if (!result.Succeeded || !saves.LastEndedSave.IsSaved || !saves.LastStartedSave.IsSaved)
                throw new InvalidOperationException($"{result} {saves.LastEndedSave} {saves.LastStartedSave}");
            Choose(session);
        }
    }
}
