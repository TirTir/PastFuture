using PastFuture.Domain.Loops;
using PastFuture.Domain.World;

namespace PastFuture.Application.Loops
{
    /// <summary>
    /// Builds a new candidate world for a loop (Handover 16-15 InitialWorldFactory, ADR-581, ADR-585). The session
    /// validates every candidate with <see cref="InitialWorldBuilder.Validate"/> itself before activating it, whatever
    /// built it. A different factory is for tests of failed transitions (LOOP_T034, T035).
    /// </summary>
    public interface ILoopWorldFactory
    {
        RuntimeWorldState Build(SessionId session, LoopId loop, SessionDefinition definition);
    }

    /// <summary>The game's factory: a fresh world from the definition (<see cref="InitialWorldBuilder.Build"/>).</summary>
    public sealed class InitialLoopWorldFactory : ILoopWorldFactory
    {
        public static readonly InitialLoopWorldFactory Instance = new InitialLoopWorldFactory();

        private InitialLoopWorldFactory()
        {
        }

        public RuntimeWorldState Build(SessionId session, LoopId loop, SessionDefinition definition) =>
            InitialWorldBuilder.Build(session, loop, definition);
    }
}
