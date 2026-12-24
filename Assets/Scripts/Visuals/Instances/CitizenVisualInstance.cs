using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Visuals.Animation;

namespace Visuals.Instances
{
    public sealed class CitizenVisualInstance
    {
        public GameObject GameObject;
        public UnityEngine.Transform Transform;
        public Animator Animator;
        public SkinnedMeshRenderer SkinRenderer;

        public readonly List<SkinMaterialSlot> SkinSlots = new();
        public AttackAnimationEventReceiver AttackEvents;
        public global::Settings.AttackHitMode HitMode;
        public global::Settings.AttackAnimationProfile AttackProfile;
        public int AttackVariant;
        
        public bool UpperBodyAttackFinishing;
        public bool UpperBodyAttackStarted;
        public bool UpperBodyAttackRequested;
        public int UpperBodyAttackType;
        public int LastAnimationState = -1;
        public Vector2 BlendDirection;
        public bool? LastAiming;
        public int LastBodyAnimationState = -1;
        public float LastDeathAmount = -1f;
        public int LastReportedFinishedAnimation = -1;
        public float3 LastEntityPosition;
        public bool HasPreviousEntityPosition;
        public bool IsExternal;
        public bool HiddenIndoors;
        public bool UpperBodyAttackHitReported;

        public sealed class SkinMaterialSlot
        {
            public int Index;
            public MaterialPropertyBlock PropertyBlock;

            public Color HealthySkinColor;
            public Color DeadSkinColor;
        }
    }
}
