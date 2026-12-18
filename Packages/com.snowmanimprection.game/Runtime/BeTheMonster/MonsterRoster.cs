// Snowman Imprection - Be the Monster: the monsters you can pick
// One MonsterRoster in the Be the Monster scene lists every playable monster. Build Game Scene fills in
// Hoarclaw (gorilla arm movement) and Broodpincer (joystick movement). To add a monster later: add an
// entry here (model, its bone names, movement type, ability, numbers, sound names). The monster selector, the round and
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
        /// Left stick walks, right stick turns smoothly, X jumps (JoystickLocomotion).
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

        [Header("Model (driven by your head and hands, see MonsterRig)")]
        public GameObject model;
        [Tooltip("How the body moves: ArmWalker = no legs, it walks on its arms (your hands); Spider = legs that step by themselves.")]
        public MonsterRigKind rig = MonsterRigKind.ArmWalker;
        [Tooltip("The model's eyes stand this many times higher than a snowman's eyes (1 = your own height).")]
        public float eyeHeightScale = 1.15f;
        [Tooltip("Bone names in the model (leave a name empty if the model doesn't have that bone).")]
        public string eyeBone = "head", headBone = "head", neckBone = "neck", spineBone = "spine", hipsBone = "pelvis";
        public string upperArmL = "upperL", foreArmL = "foreL", handL = "handL";
        public string upperArmR = "upperR", foreArmR = "foreR", handR = "handR";
        [Tooltip("Spider legs: upper / lower / foot bone name patterns with {i} = 1..legCount and {s} = L or R.")]
        public string legUpper = "Femur{i}_{s}", legLower = "Tibia{i}_{s}", legFoot = "Tarsus{i}_{s}";
        public int legCount = 0;
        [Tooltip("Bones that close with your grip (pincer thumbs) or curl (fingers): names containing these, per side.")]
        public string gripBonesL = "", gripBonesR = "";
        [Tooltip("Extra bones hidden on your own headset so they don't block your view (the head is always hidden).")]
        public string hideLocally = "";
        [Tooltip("First person: bones (name parts) around your eyes folded away on your own headset, so you look out of the " +
                 "monster and only see your arms (and body / legs when you look down). The arm bones are never folded.")]
        public string localCollapseBones = "head,neck";
        [Tooltip("First person: whole meshes (name parts) hidden on your own headset (eyes, skull).")]
        public string localHideMeshes = "";
        [Tooltip("Bones that sway on their own (tails, abdomens, palps).")]
        public string swayBones = "";
        [Tooltip("A bone that spins slowly (Hoarclaw's floating ice crown).")]
        public string spinBone = "";

        [Header("Claws (only used if the model is missing)")]
        public Color clawColor = new Color(0.7f, 0.9f, 1f);
        public bool pincers;

        [Header("Ability (the A button)")]
        public BtmAbility ability = BtmAbility.None;
        [TextArea(1, 3)] public string abilityDescription = "";

        [Header("Movement")]
        [Tooltip("Gorilla arms: launch speed multiplier (1 = like a survivor).")]
        public float jumpBoost = 1.9f;
        [Tooltip("Gorilla arms: top speed multiplier (1 = like a survivor).")]
        public float speedBoost = 1.6f;
        [Tooltip("Joystick: walking speed in m/s (real size; Player Size scales it).")]
        public float moveSpeed = 8f;
        [Tooltip("Joystick: jump speed in m/s (real size).")]
        public float jumpSpeed = 6.8f;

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

    public enum MonsterRigKind : byte { ArmWalker = 0, Spider = 1 }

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
