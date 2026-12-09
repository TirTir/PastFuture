namespace PastFuture.Bootstrap
{
    // Unity loads cannot be cancelled. Keep only the lease cleanup alive after its bootstrap/scope is destroyed.
    internal sealed class StreamingCleanup : UnityEngine.MonoBehaviour
    {
        private SliceStreamingHost _host;
        internal void Initialize(SliceStreamingHost host)
        {_host=host;UnityEngine.Object.DontDestroyOnLoad(gameObject);}
        private void Update()
        {if(_host==null||_host.PollClose())UnityEngine.Object.Destroy(gameObject);}
    }
}
