// Snowman Imprection - game mode pedestal
// A pedestal with a little figure floating above it (ShardBorn for "Be the Monster", the snowman for
// "Survival"), a sign and a JOIN button. Poke JOIN with a mitten (KeyPresser) and you go to that game
// mode's scene. You keep your room code: the network moves you to that code's room in the new mode,
// so you're only with players who are playing the same mode.
// Build Game Scene makes these (lobby: BE THE MONSTER, monster scene: SURVIVAL).

using System.Collections;
using SnowmanImprection.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SnowmanImprection.Lobby
{
    public class ModePedestal : MonoBehaviour
    {
        [Tooltip("The game mode this pedestal takes you to.")]
        public GameMode mode = GameMode.BeTheMonster;
        [Tooltip("Scene to load (its name, and it must be in Build Settings).")]
        public string sceneName = "SnowmanImprection_BeTheMonster";
        [Tooltip("The figure floating above the pedestal. It slowly turns.")]
        public Transform figure;
        public float spinDegreesPerSecond = 20f;
        public float bobHeight = 0.08f;
        [Tooltip("Shows JOIN, or JOINING... while the scene loads.")]
        public TextMesh buttonLabel;

        bool loading;
        Vector3 figureRest;

        void Start() { if (figure) figureRest = figure.localPosition; }

        void Update()
        {
            if (!figure) return;
            figure.Rotate(0f, spinDegreesPerSecond * Time.deltaTime, 0f, Space.World);
            figure.localPosition = figureRest + Vector3.up * Mathf.Sin(Time.time * 1.3f) * bobHeight;
        }

        /// Takes this player to the pedestal's game mode (also callable from code or a test button).
        public void Join()
        {
            if (loading) return;
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"[Snowman] Scene '{sceneName}' isn't in Build Settings. Run Tools > Snowman Imprection > Build Game Scene again.");
                if (buttonLabel) buttonLabel.text = "MISSING";
                return;
            }
            loading = true;
            if (buttonLabel) buttonLabel.text = "JOINING...";
            // switch rooms now (same code, new mode); the new scene's GameModeScene confirms it
            if (SnowmanNetwork.Instance) SnowmanNetwork.Instance.SetMode(mode);
            StartCoroutine(Load());
        }

        IEnumerator Load()
        {
            yield return new WaitForSeconds(0.3f); // let the button press be seen and felt
            var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            while (op != null && !op.isDone) yield return null;
        }
    }
}
