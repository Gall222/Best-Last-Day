using UnityEngine;

namespace Settings
{
    [CreateAssetMenu(menuName = "Game/Combat/Attack Geometry", fileName = "AttackGeometry")]
    public sealed class AttackGeometryProfile : ScriptableObject
    {
        public HumanBodyBones bone = HumanBodyBones.RightHand;
        public Vector3 localOffset;
        [Min(0.001f)] public float radius = 0.12f;

        public bool IsValid => (uint)bone < (uint)HumanBodyBones.LastBone &&
            radius > 0f && float.IsFinite(radius) && float.IsFinite(localOffset.sqrMagnitude);

        private void OnValidate()
        {
            if (!IsValid)
                Debug.LogWarning("Проверьте кость, смещение и положительный радиус сферы.", this);
        }
    }
}
