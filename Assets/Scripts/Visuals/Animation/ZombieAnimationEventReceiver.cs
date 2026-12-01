using UnityEngine;

namespace Visuals.Animation
{
    public sealed class ZombieAnimationEventReceiver : UnityEngine.MonoBehaviour
    {
        public bool HitEventReceived { get; private set; }

        public void OnAttackHit()
        {
            HitEventReceived = true;
        }

        public bool ConsumeHitEvent()
        {
            if (!HitEventReceived)
                return false;

            HitEventReceived = false;
            return true;
        }
        
        public static ZombieAnimationEventReceiver GetOrAdd(Animator animator)
        {
            if (animator == null)
                return null;

            var receiver = animator.GetComponent<ZombieAnimationEventReceiver>();

            if (receiver == null)
                receiver = animator.gameObject.AddComponent<ZombieAnimationEventReceiver>();

            return receiver;
        }
    }
}