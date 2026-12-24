using System;
using System.Collections.Generic;
using UnityEngine;

namespace Settings
{
    public enum AttackHitMode : byte { NormalizedTime, HitWindows }

    [CreateAssetMenu(menuName = "Game/Combat/Attack Animation", fileName = "AttackAnimation")]
    public sealed class AttackAnimationProfile : ScriptableObject
    {
        [Serializable]
        public sealed class Window
        {
            public AttackGeometryProfile geometry;
            [Min(1)] public int maxTargets = 1;
            [Min(0)] public int hitGroup;
        }

        [Tooltip("Временный порог NormalizedTime до перехода на окна контакта.")]
        [Range(0, 1)] public float normalizedHitTime = 0.5f;
        public AnimationClip clip;
        [Tooltip("Индекс элемента совпадает с Int Parameter обоих событий окна.")]
        public List<Window> windows = new() { new Window() };

        public bool IsValid
        {
            get
            {
                if (!float.IsFinite(normalizedHitTime) || normalizedHitTime < 0 || normalizedHitTime > 1 || !clip || windows == null || windows.Count == 0)
                    return false;
                foreach (var window in windows)
                    if (window == null || !window.geometry || !window.geometry.IsValid ||
                        window.maxTargets < 1 || window.hitGroup < 0)
                        return false;
                return true;
            }
        }

        private void OnValidate()
        {
            if (!IsValid)
                Debug.LogWarning("Проверьте время попадания, клип, геометрию и параметры каждого окна.", this);
        }
    }
}
