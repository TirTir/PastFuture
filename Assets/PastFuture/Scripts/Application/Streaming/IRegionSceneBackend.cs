namespace PastFuture.Application.Streaming
{
    public interface IRegionSceneOperation
    { bool IsDone { get; } string Error { get; } }
    /// <summary>Owned local scene leases. Close/PollClose must reclaim a load that completes after cancellation.</summary>
    public interface IRegionSceneBackend
    {
        IRegionSceneOperation Load(string scene);
        IRegionSceneOperation Unload(string scene);
        bool Activate(string scene);
        void Close();
        bool PollClose();
    }
}
