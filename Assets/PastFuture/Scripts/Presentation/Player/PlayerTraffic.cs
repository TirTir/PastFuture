using PastFuture.Application.Transit;
using PastFuture.UnityAdapters.Transit;

namespace PastFuture.Presentation.Player
{
    /// <summary>Owns the view of the loop's driven car (ADR-649), one per loop. The player can do nothing with it.</summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerTraffic : UnityEngine.MonoBehaviour
    {
        public CarView Car { get; private set; }

        public void Initialize(VehicleRunService run)
        {
            RemoveCar();
            if (run?.Definition == null) return;
            // The name says nothing about whose it is.
            var car = new UnityEngine.GameObject("Car_" + run.Definition.Vehicle.Value);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(car, gameObject.scene);
            Car = car.AddComponent<CarView>();
            Car.Initialize(run);
        }

        private void RemoveCar()
        {
            if (Car != null) Destroy(Car.gameObject);
            Car = null;
        }

        private void OnDestroy() => RemoveCar();
    }
}
