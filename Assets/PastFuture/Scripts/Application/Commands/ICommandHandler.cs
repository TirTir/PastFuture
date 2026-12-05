namespace PastFuture.Application.Commands
{
    /// <summary>
    /// Carries out Commands of one type against the latest state (Handover 16-4, ADR-050 title, ADR-579). Called only
    /// by the SimulationCoordinator at a processing boundary. Re-validate everything that may have changed since
    /// submission, then make at most one world commit through <see cref="CommandContext.Commit"/>.
    /// Do not submit or tick from here except through <see cref="CommandContext"/>; Commands you submit run at the next
    /// boundary.
    /// </summary>
    public interface ICommandHandler
    {
        CommandHandlerResult Handle(CommandContext context);
    }
}
