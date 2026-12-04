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
        [Min(1)] public int humanHandAttackVariants = 4;
        [Min(1)] public int zombieHandAttackVariants = 2;
    }
}