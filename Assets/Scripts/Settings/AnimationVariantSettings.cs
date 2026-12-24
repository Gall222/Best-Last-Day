using UnityEngine;

namespace Settings
{
    [CreateAssetMenu(fileName = "AnimationVariantSettings", menuName = "Game/Settings/Animation Variants")]
    public class AnimationVariantSettings : ScriptableObject
    {
        [System.Serializable]
        public sealed class Binding
        {
            public AttackAnimationSet set;
            // Generated in the same order as the Blend Tree children. Never edit by hand.
            [HideInInspector] public AnimationClip[] motions;

            public bool Matches(AnimationClip[] clips)
            {
                if (motions == null || motions.Length != clips.Length) return false;
                for (int i = 0; i < clips.Length; i++)
                    if (motions[i] != clips[i]) return false;
                return true;
            }

            public bool Ready()
            {
                if (!set || !set.ValidateSet(out _) || motions == null || set.profiles.Count != motions.Length)
                    return false;
                for (int i = 0; i < motions.Length; i++)
                    if (set.profiles[i].clip != motions[i]) return false;
                return true;
            }

            public bool TryPick(out AttackAnimationProfile profile, out int variant)
            {
                profile = null;
                variant = -1;
                if (!set || set.profiles == null || motions == null || motions.Length == 0 ||
                    set.profiles.Count != motions.Length) return false;
                variant = Random.Range(0, motions.Length);
                profile = set.profiles[variant];
                return profile && profile.IsValid && profile.clip == motions[variant];
            }
        }

        public Binding humanHand = new();
        public Binding zombieHand = new();
        [Header("Combat Body")]
        [Min(0.01f)] public float combatBodyRadius = 0.30f;
        [Min(0.02f)] public float combatBodyHeight = 1.75f;
        [Min(0.02f)] public float proneBodyHeight = 0.60f;

        [Header("Attack Windows")]
        public bool logAttackWindows;
#if UNITY_EDITOR
        [Tooltip("Контакты ручных атак зомби, препятствия и применение урона.")]
        public bool logManualZombieHits;
#endif
    }
}
