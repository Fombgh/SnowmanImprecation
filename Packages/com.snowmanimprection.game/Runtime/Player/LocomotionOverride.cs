// Snowman Imprection - lets a game mode take over moving the player.
// Be the Monster turns off the desktop test walking (WASD) while you're knocked down, held by the monster,
// frozen in the monster's den, or playing a joystick monster (which reads WASD itself).

namespace SnowmanImprection.Player
{
    public static class LocomotionOverride
    {
        /// True = DesktopTestControls doesn't move the body (it still moves the head and hands).
        public static bool DesktopWalkingBlocked;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => DesktopWalkingBlocked = false;
    }
}
