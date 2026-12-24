#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Settings
{
    internal static class AttackAnimationSynchronizer
    {
        private const string Menu = "Tools/Combat/Synchronize Attack Animations";
        private const string ControllerPath = "Assets/Resources/Animations/People Animator.controller";
        private const string SettingsPath = "Assets/Settings/AnimationVariant.asset";

        [MenuItem(Menu, true)]
        private static bool CanSynchronize() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem(Menu)]
        private static void Synchronize()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var config = AssetDatabase.LoadAssetAtPath<AnimationVariantSettings>(SettingsPath);
            if (!controller || !config || controller.layers.Length < 2 ||
                controller.layers[1].name != "UpperBodyAttack" ||
                !Array.Exists(controller.parameters, p => p.name == "AttackVariant" &&
                                                          p.type == AnimatorControllerParameterType.Float))
            {
                Debug.LogError("Проверьте People Animator, слой UpperBodyAttack, AttackVariant и AnimationVariant.");
                return;
            }

            var states = controller.layers[1].stateMachine.states;
            int undo = -1;
            try
            {
                var human = new Plan(states, "HumanHandAttack", config.humanHand);
                var zombie = new Plan(states, "ZombieHandAttack", config.zombieHand);
                if (human.Tree == zombie.Tree) throw new InvalidOperationException("Две атаки используют одно дерево.");
                if (!human.Changed && !zombie.Changed)
                {
                    Debug.Log("Наборы и деревья атак уже синхронизированы.");
                    return;
                }

                Undo.IncrementCurrentGroup();
                undo = Undo.GetCurrentGroup();
                Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { human.Tree, zombie.Tree, config },
                    "Synchronize Attack Animations");
                human.Apply();
                zombie.Apply();
                if (human.Changed || zombie.Changed)
                    throw new InvalidOperationException("Не удалось проверить пороги после записи.");
                EditorUtility.SetDirty(config);
                Undo.CollapseUndoOperations(undo);
                undo = -1;
                Debug.Log("Атаки синхронизированы. Сохраните изменения проекта (File → Save Project).", config);
            }
            catch (Exception error)
            {
                if (undo >= 0) Undo.RevertAllDownToGroup(undo);
                Debug.LogError("Синхронизация отменена. " + error.Message, config);
            }
        }

        private sealed class Plan
        {
            public readonly BlendTree Tree;
            private readonly AnimationVariantSettings.Binding binding;
            private readonly AnimationClip[] clips;

            public Plan(ChildAnimatorState[] states, string state, AnimationVariantSettings.Binding source)
            {
                binding = source;
                if (source == null || !source.set) throw new InvalidOperationException(state + " — нет набора.");
                if (!source.set.ValidateSet(out var error)) throw new InvalidOperationException(error);
                foreach (var child in states)
                {
                    if (child.state.name != state) continue;
                    if (Tree || !(child.state.motion is BlendTree tree))
                        throw new InvalidOperationException(state + " — неверное или повторное состояние.");
                    Tree = tree;
                }
                if (!Tree || Tree.blendType != BlendTreeType.Simple1D || Tree.blendParameter != "AttackVariant" ||
                    AssetDatabase.GetAssetPath(Tree) != ControllerPath)
                    throw new InvalidOperationException(state + " — ожидается встроенное дерево 1D AttackVariant.");

                clips = new AnimationClip[source.set.profiles.Count];
                for (int i = 0; i < clips.Length; i++)
                {
                    var profile = source.set.profiles[i];
                    CheckEvents(profile, AnimationUtility.GetAnimationEvents(profile.clip));
                    clips[i] = profile.clip;
                }
            }

            public bool Changed
            {
                get
                {
                    if (!binding.Matches(clips) || Tree.useAutomaticThresholds) return true;
                    var children = Tree.children;
                    if (children.Length != clips.Length) return true;
                    for (int i = 0; i < children.Length; i++)
                        if (children[i].motion != clips[i] || children[i].threshold != i) return true;
                    return false;
                }
            }

            public void Apply()
            {
                if (!Changed) return;
                var old = Tree.children;
                var next = new ChildMotion[clips.Length];
                for (int i = 0; i < next.Length; i++)
                {
                    var clip = clips[i];
                    int existing = Array.FindIndex(old, child => child.motion == clip);
                    next[i] = existing >= 0 ? old[existing] : new ChildMotion
                        { motion = clip, timeScale = 1f, directBlendParameter = "AttackVariant" };
                    next[i].threshold = i;
                }
                Tree.useAutomaticThresholds = false;
                Tree.children = next;
                binding.motions = clips;
                EditorUtility.SetDirty(Tree);
            }
        }

        private static void CheckEvents(AttackAnimationProfile profile, AnimationEvent[] events)
        {
            var phase = new int[profile.windows.Count];
            var starts = new float[phase.Length];
            foreach (var e in events)
            {
                bool start = e.functionName == "OnHitWindowStart";
                if (!start && e.functionName != "OnHitWindowEnd") continue;
                int i = e.intParameter;
                if ((uint)i >= phase.Length || phase[i] != (start ? 0 : 1) ||
                    (!start && e.time <= starts[i]))
                    throw new InvalidOperationException($"{profile.name} — проверьте индекс и порядок событий окна {i}.");
                if (start) starts[i] = e.time;
                phase[i]++;
            }
            for (int i = 0; i < phase.Length; i++)
                if (phase[i] != 2)
                    throw new InvalidOperationException($"{profile.name} — нет пары Start/End окна {i}.");
        }
    }
}
#endif
