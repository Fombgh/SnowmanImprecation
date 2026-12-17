// Snowman Imprection - game modes
// One per scene: says which game mode the scene is. When the scene loads it tells the network,
// which moves you to the room with your code in this mode (same code, only players in this mode).
// Build Game Scene puts one in the main scene (Survival) and in the Be the Monster scene.

using UnityEngine;

namespace SnowmanImprection.Net
{
    [DefaultExecutionOrder(-90)] // after SnowmanNetwork (-100) wakes up, before it connects in Start
    public class GameModeScene : MonoBehaviour
    {
        public GameMode mode = GameMode.Survival;

        /// The mode of the scene that's loaded now.
        public static GameMode Current { get; private set; } = GameMode.Survival;

        void Awake()
        {
            Current = mode;
            if (SnowmanNetwork.Instance) SnowmanNetwork.Instance.SetMode(mode);
        }
    }
}
