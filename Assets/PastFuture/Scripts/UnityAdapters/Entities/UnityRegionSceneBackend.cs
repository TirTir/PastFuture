using System;
using System.Collections.Generic;
using PastFuture.Application.Streaming;
using UnityEngine.SceneManagement;

namespace PastFuture.UnityAdapters.Entities
{
    public sealed class UnityRegionSceneBackend : IRegionSceneBackend
    {
        private readonly List<string> _owned=new List<string>();
        private IRegionSceneOperation _pending;
        private bool _closing;
        public IRegionSceneOperation Load(string scene)
        {
            if(_closing)throw new ObjectDisposedException(nameof(UnityRegionSceneBackend));
            if(_pending!=null&&!_pending.IsDone)throw new InvalidOperationException("Only one scene operation is allowed.");
            if(!_owned.Contains(scene))_owned.Add(scene);
            if(SceneManager.GetSceneByName(scene).isLoaded)return _pending=new Operation(null,null);
            try
            {
                if(!UnityEngine.Application.CanStreamedLevelBeLoaded(scene))return _pending=new Operation(null,"Scene is not available: "+scene);
                return _pending=new Operation(SceneManager.LoadSceneAsync(scene,LoadSceneMode.Additive),null);
            }
            catch(Exception e){return _pending=new Operation(null,e.Message);}
        }
        public IRegionSceneOperation Unload(string scene)
        {
            if(_pending!=null&&!_pending.IsDone)throw new InvalidOperationException("A scene operation is still running.");
            var loaded=SceneManager.GetSceneByName(scene);
            if(!loaded.isLoaded){_owned.Remove(scene);return _pending=new Operation(null,null);}
            Deactivate(loaded);
            var op=SceneManager.UnloadSceneAsync(loaded);
            _owned.Remove(scene);
            return _pending=new Operation(op,null);
        }
        public bool Activate(string scene)
        {
            if(_closing)return false;
            var loaded=SceneManager.GetSceneByName(scene);if(!loaded.isLoaded)return false;
            foreach(var root in loaded.GetRootGameObjects())root.SetActive(true);
            return true;
        }
        private static void Deactivate(Scene scene)
        {foreach(var root in scene.GetRootGameObjects())root.SetActive(false);}
        public void Close()
        {
            _closing=true;
            foreach(var name in _owned){var scene=SceneManager.GetSceneByName(name);if(scene.isLoaded)Deactivate(scene);}
        }
        public bool PollClose()
        {
            if(!_closing)throw new InvalidOperationException("Close first.");
            if(_pending!=null&&!_pending.IsDone)return false;
            while(_owned.Count>0)
            {
                var name=_owned[_owned.Count-1];var scene=SceneManager.GetSceneByName(name);
                if(scene.isLoaded){Unload(name);return false;}
                _owned.Remove(name);
            }
            return true;
        }
        private sealed class Operation:IRegionSceneOperation
        {
            private readonly UnityEngine.AsyncOperation _operation;
            public Operation(UnityEngine.AsyncOperation operation,string error){_operation=operation;Error=error;}
            public bool IsDone=>_operation==null||_operation.isDone;
            public string Error { get; }
        }
    }
}
