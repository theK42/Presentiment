using System.Threading;
using System.Threading.Tasks;
using Heartwood;
using UnityEngine;

namespace Presentiment
{
    public class Game : Heartwood.Game
    {
        // Typed accessor so game code doesn't have to cast Core.Instance.Game on every call.
        public static Game Instance => (Game)Core.Instance.Game;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        private static void Register()
        {
            Core.RegisterGame(() => new Game());
        }

        public override Task StartAsync(CancellationToken ct)
        {
            // Game startup goes here.
            return Task.CompletedTask;
        }
    }
}
