using System;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace Components
{
    // Endpoints are hemisphere centres relative to the character root, in metres at scale 1.
    [Serializable]
    public struct CapsuleShape
    {
        public float3 LocalA;
        public float3 LocalB;
        [Min(0f)] public float Radius;

        // Prone shapes are authored with the head towards local +Z.
        public readonly CapsuleShape ForFall(LyingPose pose)
        {
            var shape = this;
            if (pose == LyingPose.Back)
            {
                shape.LocalA.z = -shape.LocalA.z;
                shape.LocalB.z = -shape.LocalB.z;
            }
            return shape;
        }

        public readonly void ToWorld(in LocalTransform root, out float3 a, out float3 b, out float radius)
        {
            a = root.TransformPoint(LocalA);
            b = root.TransformPoint(LocalB);
            radius = Radius * math.abs(root.Scale);
        }
    }

    [Serializable]
    public struct CharacterBody : IComponentData
    {
        [Header("Combat")]
        public CapsuleShape Combat;
        public CapsuleShape ProneCombat;

        [Header("Movement")]
        [Min(0f)] public float MovementHeight;
        [Min(0f)] public float MovementRadius;
        [Min(0f)] public float GroundClearance;

        [Header("Mechanical collisions")]
        [Min(0f)] public float CollisionRadius;
        public readonly float WorldCollisionRadius(float scale) => CollisionRadius * math.abs(scale);

        [Header("Selection")]
        public CapsuleShape Pick;
        [Tooltip("Forward fall. Mirror local Z for a backward fall.")]
        public CapsuleShape PronePick;

        [Header("Selection ring")]
        [Min(0f)] public float RingRadius;

        [Header("Perception")]
        public float3 EyePoint;
        public float3 SightTarget;

        [Header("Camera")]
        public float3 Focus;
        public float3 AimFocus;
        [Tooltip("Offset along camera right, separate from the aim pivot.")]
        public float ShoulderOffset;

        [Header("Ground melee")]
        [Min(0f)] public float MaxMeleeHeightDifference;
    }
}
