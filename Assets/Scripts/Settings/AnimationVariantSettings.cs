using UnityEngine;

namespace Settings
{
    [CreateAssetMenu(
        fileName = "AnimationVariantSettings",
        menuName = "Game/Settings/Animation Variants"
    )]
    public class AnimationVariantSettings : ScriptableObject
    {
        [Header("Attack Variants")]
        [Range(1, 4)] public int humanHandAttackVariants = 4;
        [Tooltip("Normalized contact time for HumanHandAttack thresholds 0, 1, 2 and 3.")]
        public Vector4 humanHandHitTimes = new Vector4(0.5f, 0.5f, 0.5f, 0.5f);
        [Min(1)] public int zombieHandAttackVariants = 2;
    }
}