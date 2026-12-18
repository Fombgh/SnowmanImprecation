// Snowman Imprection - Be the Monster: the monsters you can pick
// One MonsterRoster in the Be the Monster scene lists every playable monster. Build Game Scene fills in
// Hoarclaw (gorilla arm movement) and Broodpincer (joystick movement). To add a monster later: add an
// entry here (model, clips, movement type, numbers, sound names). The monster selector, the round and
// the monster visuals all read this list, so nothing else needs changing.
// The order of the list is what goes over the network (index), so every headset must have the same list.

using System;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public enum MonsterMovement : byte
    {
        /// Push off surfaces with your hands (the game's Gorilla Tag-style locomotion), stronger launches.
        GorillaArms = 0,
        /// Left stick walks, right stick turns smoothly, A jumps (JoystickLocomotion).
        Joystick = 1,
    }

    [Serializable]
    public class MonsterDefinition
    {
        [Tooltip("Saved in your preferences (keep it the same when renaming).")]
        public string key = "monster";
        public string displayName = "Monster";
        public MonsterMovement movement = MonsterMovement.GorillaArms;
        [TextArea(2, 5)] public string description = "";
        public Color accent = Color.red;

        [Header("Model (seen by the other players)")]
        public GameObject model;
        [Tooltip("Every animation clip of the model (Build Game Scene fills these from the .glb).")]
        public AnimationClip[] clips = Array.Empty<AnimationClip>();
        [Tooltip("How tall the model is, in snowman heights (the snowman is about 1.75 m before Player Size).")]
        public float heightInSnowmen = 1.7f;
        [Tooltip("Push the model back from your head (in model heights) so your head sits at its front.")]
        public float backOffset = 0.18f;
        public string idleClip = "Idle", walkClip = "Walk", runClip = "Run", airClip = "", attackClip = "Attack", grabClip = "", roarClip = "";
        [Tooltip("Speed (m/s at real size) the walk / run clips are made for, so feet don't slide.")]
        public float walkClipSpeed = 1.4f, runClipSpeed = 3.4f;

        [Header("Claws (on your hands, seen by everyone)")]
        public Color clawColor = new Color(0.7f, 0.9f, 1f);
        public bool pincers;

        [Header("Movement")]
        [Tooltip("Gorilla arms: launch speed multiplier (1 = like a survivor).")]
        public float jumpBoost = 1.3f;
        [Tooltip("Joystick: walking speed in m/s (real size; Player Size scales it).")]
        public float moveSpeed = 3.1f;
        [Tooltip("Joystick: jump speed in m/s (real size).")]
        public float jumpSpeed = 3.4f;

        [Header("Combat")]
        [Tooltip("Hand speed (m/s, real size) a punch needs to count.")]
        public float punchSpeed = 2.2f;
        [Tooltip("How far a punch knocks a survivor (m/s, real size).")]
        public float knockback = 4.5f;

        [Header("Sounds (names in Resources/SnowmanImprection/Sounds; numbered sets like Hoar_Growl1..3)")]
        public string growlSet = "Hoar_Growl";
        public string roar = "Hoar_Roar";
        public string stepSet = "Hoar_Step";
        public string idleLoop = "Hoar_Loop";
        public string attackSet = "Btm_Whoosh";
        public string grabSound = "Btm_Grab";
    }

    public class MonsterRoster : MonoBehaviour
    {
        public static MonsterRoster Instance { get; private set; }

        public MonsterDefinition[] monsters = Array.Empty<MonsterDefinition>();
        [Tooltip("Used when a player hasn't picked a monster yet.")]
        public int defaultMonster = 0;

        public int Count => monsters.Length;

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public MonsterDefinition Get(int index)
        {
            if (monsters.Length == 0) return null;
            if (index < 0 || index >= monsters.Length) index = Mathf.Clamp(defaultMonster, 0, monsters.Length - 1);
            return monsters[index];
        }

        public int IndexOf(string key)
        {
            for (int i = 0; i < monsters.Length; i++) if (monsters[i] != null && monsters[i].key == key) return i;
            return -1;
        }

        public static string MovementLabel(MonsterMovement m) => m == MonsterMovement.Joystick ? "JOYSTICK MOVEMENT" : "GORILLA ARM MOVEMENT";
    }
}
