using System;
using System.Collections.Generic;
using UnityEngine;

namespace Settings
{
    public enum AttackHitMode : byte { Door, HitWindows }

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

        [Tooltip("Только для атаки зомби по двери. Удары по персонажам используют события окон.")]
        [Range(0, 1)] public float doorHitTime = 0.5f;
        public AnimationClip clip;
        [Tooltip("Индекс элемента совпадает с Int Parameter обоих событий окна.")]
        public List<Window> windows = new() { new Window() };

        public bool IsValid
        {
            get
            {
                if (!float.IsFinite(doorHitTime) || doorHitTime < 0 || doorHitTime > 1 || !clip || windows == null || windows.Count == 0)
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
