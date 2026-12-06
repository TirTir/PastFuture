namespace PastFuture.Application.Persistence
{
    /// <summary>
    /// Save and load requests from the presentation (debug keys now, menus later; ADR-590). A request is only noted: the
    /// owner of the session carries it out at a stable boundary — a save right after the next Tick, a load before the
    /// next Tick followed by a scene reload — so that no view or callback runs inside it.
    /// </summary>
    public interface ISaveLoadRequests
    {
        /// <summary>False when the game has no save folder; requests are then refused.</summary>
        bool IsSavingAvailable { get; }

        /// <summary>Asks for a manual save of the session. Returns false if saving is not available.</summary>
        bool RequestSave();

        /// <summary>Asks to replace the session with its current save generation. Returns false if saving is not available.</summary>
        bool RequestLoad();
    }
}
