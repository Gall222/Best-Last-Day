using System.Collections.Generic;
using UnityEngine;

namespace Visuals.Instances
{
    public sealed class CitizenVisualInstance
    {
        public GameObject GameObject;
        public UnityEngine.Transform Transform;
        public Animator Animator;
        public SkinnedMeshRenderer SkinRenderer;

        public readonly List<SkinMaterialSlot> SkinSlots = new();

        public int LastAnimationState = -1;
        public int LastBodyAnimationState = -1;
        public float LastDeathAmount = -1f;
        public int LastReportedFinishedAnimation = -1;

        public sealed class SkinMaterialSlot
        {
            public int Index;
            public MaterialPropertyBlock PropertyBlock;

            public Color HealthySkinColor;
            public Color DeadSkinColor;
        }
    }
}