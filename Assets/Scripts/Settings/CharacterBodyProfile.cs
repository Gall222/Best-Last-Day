using Components;
using UnityEngine;

namespace Settings
{
    [CreateAssetMenu(fileName = "CharacterBody", menuName = "Game/Settings/Character Body Profile")]
    public sealed class CharacterBodyProfile : ScriptableObject
    {
        [SerializeField] private CharacterBody body;
        public CharacterBody Body => body;

        // Existing authoring objects have no serialized override. Resolve only during baking or creation.
        public static CharacterBodyProfile Resolve(CharacterBodyProfile profile)
        {
            if (profile) return profile;
            const string resource = "HumanBody";
#if UNITY_EDITOR
            if (!Application.isPlaying)
                profile = UnityEditor.AssetDatabase.LoadAssetAtPath<CharacterBodyProfile>(
                    "Assets/Resources/" + resource + ".asset");
            else
#endif
                profile = Resources.Load<CharacterBodyProfile>(resource);
            if (!profile)
                throw new System.InvalidOperationException("Missing default body profile: Resources/HumanBody.asset");
            return profile;
        }
    }
}
