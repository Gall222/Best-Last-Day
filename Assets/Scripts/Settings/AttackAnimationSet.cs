using System.Collections.Generic;
using UnityEngine;

namespace Settings
{
    [CreateAssetMenu(menuName = "Game/Combat/Attack Animation Set", fileName = "AttackSet")]
    public sealed class AttackAnimationSet : ScriptableObject
    {
        public List<AttackAnimationProfile> profiles = new();

        public bool ValidateSet(out string error)
        {
            error = "Пустой набор атак";
            if (profiles == null || profiles.Count == 0) return false;
            var clips = new HashSet<AnimationClip>();
            for (int i = 0; i < profiles.Count; i++)
            {
                var p = profiles[i];
                error = $"{name} [{i}] — отсутствует профиль, клип или корректная геометрия окна";
                if (!p || !p.IsValid) return false;
                error = $"{name} [{i}] — повтор клипа {p.clip.name}";
                if (!clips.Add(p.clip)) return false;
            }
            error = null;
            return true;
        }
    }
}
