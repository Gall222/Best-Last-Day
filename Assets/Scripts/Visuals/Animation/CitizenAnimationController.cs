using Components;
using Settings;
using Visuals.Instances;

namespace Visuals.Animation
{
    public sealed class CitizenAnimationController
    {
        private readonly CitizenAnimationSelector _selector;
        private readonly CitizenAnimatorDriver _animatorDriver;

        public CitizenAnimationController(
            AnimationVariantSettings variantSettings)
        {
            _selector = new CitizenAnimationSelector();
            _animatorDriver = new CitizenAnimatorDriver(variantSettings);
        }

        public void UpdateAnimation(
            CitizenVisualInstance visual,
            CitizenState citizenState,
            BodyState bodyState,
            LyingPose lyingPose,
            bool showTerrified, CitizenAnimationState locomotion = CitizenAnimationState.None,
            UnityEngine.Vector2 direction = default)
        {
            if (visual == null || visual.Animator == null)
                return;

            CitizenAnimationState animationState =
                _selector.GetAnimationState(
                    citizenState,
                    bodyState,
                    lyingPose,
                    showTerrified
                );

            if (bodyState == BodyState.Standing && citizenState == CitizenState.Idle &&
                locomotion != CitizenAnimationState.None)
                animationState = locomotion;
            _animatorDriver.Play(visual, animationState, direction);
        }
        
        public bool IsAnimationFinished(
            CitizenVisualInstance visual,
            CitizenState citizenState,
            BodyState bodyState,
            LyingPose lyingPose)
        {
            if (bodyState != BodyState.Falling &&
                bodyState != BodyState.GettingUp)
                return false;

            CitizenAnimationState animationState =
                _selector.GetAnimationState(
                    citizenState,
                    bodyState,
                    lyingPose
                );

            return _animatorDriver.IsAnimationFinished(
                visual,
                animationState
            );
        }
        
        public void UpdateZombieAnimation(
            CitizenVisualInstance visual,
            BodyState bodyState,
            LyingPose lyingPose,
            bool isMoving,
            UnityEngine.Vector2 direction)
        {
            if (visual == null || visual.Animator == null)
                return;

            CitizenAnimationState animationState;

            if (bodyState != BodyState.Standing)
            {
                animationState = _selector.GetAnimationState(
                    CitizenState.Zombie,
                    bodyState,
                    lyingPose
                );
            }
            else
            {
                animationState = _selector.GetZombieAnimationState(
                    isMoving,
                    false
                );
            }

            _animatorDriver.Play(visual, animationState, direction);
        }

        public void UpdateHandAttack(CitizenVisualInstance visual, ref CitizenMelee swing, bool aiming)
        {
            if (visual == null || visual.Animator == null || !visual.Animator.isActiveAndEnabled)
            {
                _animatorDriver.CancelUpperBodyAttack(visual);
                swing.Phase = MeleePhase.Finished;
                return;
            }

            if (swing.Phase == MeleePhase.Starting)
            {
                // Once the Animator has entered the blend, the swing must finish even without aim.
                if (swing.Manual && !aiming &&
                    !CitizenAnimatorDriver.EnteringHandAttack(visual.Animator))
                {
                    _animatorDriver.CancelUpperBodyAttack(visual);
                    swing.EndSwing(swing.Cooldown);
                    return;
                }
                var status = _animatorDriver.UpdateUpperBodyAttackStart(visual, CitizenAnimatorDriver.HumanHand);
                // Waiting for a ready layer is distinct from a dispatched Animator request.
                if (swing.Manual && visual.UpperBodyAttackRequested)
                    swing.ManualDirectionLocked = true;
                if (status == CitizenAnimatorDriver.AttackStartStatus.Waiting)
                    return;
                swing.Phase = status == CitizenAnimatorDriver.AttackStartStatus.Started
                    ? MeleePhase.Playing : MeleePhase.Finished;
            }

            if (swing.Phase != MeleePhase.Playing)
                return;
            if (!visual.UpperBodyAttackStarted)
            {
                swing.Phase = MeleePhase.Finished;
                return;
            }
            if (swing.HitConsumed == 0 && _animatorDriver.IsUpperBodyAttackHitTime(visual))
                swing.HitPending = 1;
            if (_animatorDriver.UpdateUpperBodyAttack(visual))
                swing.Phase = MeleePhase.Finished;
        }

        public CitizenAnimatorDriver.AttackStartStatus UpdateZombieAttackStart(
            CitizenVisualInstance visual,
            int attackType)
        {
            return _animatorDriver.UpdateUpperBodyAttackStart(visual, attackType);
        }

        public void CancelUpperBodyAttack(CitizenVisualInstance visual)
        {
            _animatorDriver.CancelUpperBodyAttack(visual);
        }

        public bool UpdateZombieAttack(CitizenVisualInstance visual)
        {
            return _animatorDriver.UpdateUpperBodyAttack(visual);
        }
        
        public bool IsZombieAttackHitTime(CitizenVisualInstance visual, ref ZombieAttack attack)
        {
            if (!_animatorDriver.IsUpperBodyAttackHitTime(visual, out int variant, out float time))
                return false;
#if UNITY_EDITOR
            attack.TraceHit = attack.Manual && _animatorDriver.LogManualZombieHits;
            if (attack.TraceHit)
            {
                attack.HitVariant = variant;
                attack.HitNormalizedTime = time;
            }
#endif
            return true;
        }
    }
}
