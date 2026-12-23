using UnityEngine;

namespace Visuals.Animation.Constants
{
    public static class AnimatorStateHashes
    {
        public static readonly int AnimState =
            Animator.StringToHash("AnimState");

        public static readonly int MoveX = Animator.StringToHash("MoveX");
        public static readonly int MoveY = Animator.StringToHash("MoveY");

        // Human animations
        public static readonly int Idle =
            Animator.StringToHash("Base Layer.idle");

        public static readonly int Walking =
            Animator.StringToHash("Base Layer.walking");

        public static readonly int SlowRun =
            Animator.StringToHash("Base Layer.slow run");

        public static readonly int FallingDownBack =
            Animator.StringToHash("Base Layer.Falling Down Back");

        public static readonly int FallingDownFront =
            Animator.StringToHash("Base Layer.Falling Down Front");

        public static readonly int StandUpFromBack =
            Animator.StringToHash("Base Layer.Stand Up From Back");

        public static readonly int StandUpFromFace =
            Animator.StringToHash("Base Layer.Stand Up From Face");

        // Zombie animations
        public static readonly int ZombieIdle =
            Animator.StringToHash("Base Layer.Zombie Idle");

        public static readonly int ZombieCrawl =
            Animator.StringToHash("Base Layer.Zombie Crawl");

        public static readonly int ZombieWalk =
            Animator.StringToHash("Base Layer.Zombie Walk");

        public static readonly int ZombieRun =
            Animator.StringToHash("Base Layer.Zombie Run");
        
        public static readonly int UpperBodyAttack =
            Animator.StringToHash("UpperBodyAttack");
        
        public static readonly int AttackVariant =
            Animator.StringToHash("AttackVariant");
        
        public static readonly int ZombieNeckBite =
            Animator.StringToHash("ZombieNeckBite");
        
        public static readonly int ZombieHandAttack =
            Animator.StringToHash("ZombieHandAttack");

        public static readonly int UpperBodyAttackEmpty =
            Animator.StringToHash("Empty");
        
        public static readonly int HumanHandAttack =
            Animator.StringToHash("HumanHandAttack");
    }
}
