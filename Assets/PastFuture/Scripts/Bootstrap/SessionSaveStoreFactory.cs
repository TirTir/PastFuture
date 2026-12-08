using PastFuture.Application.Persistence;
using PastFuture.Domain.Loops;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Bootstrap
{
    /// <summary>Composition boundary for the file store. Callers depend on the Application contract.</summary>
    public static class SessionSaveStoreFactory
    {
        public static ISessionSaveStore Create(string savesRoot,SessionId session) => new FileSessionSaveStore(savesRoot,session);
    }
}
