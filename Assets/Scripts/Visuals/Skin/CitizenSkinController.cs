using UnityEngine;
using Visuals.Instances;

namespace Visuals.Skin
{
    public sealed class CitizenSkinController
    {
        private static readonly int HealthySkinColorId =
            Shader.PropertyToID("_HealthySkinColor");

        private static readonly int DeadSkinColorId =
            Shader.PropertyToID("_DeadSkinColor");

        private static readonly int DeathAmountId =
            Shader.PropertyToID("_DeathAmount");

        private static readonly int[] SkinMaterialSlots =
        {
            1, 2, 6, 7
        };

        public void Initialize(CitizenVisualInstance visual)
        {
            if (visual.SkinRenderer == null)
            {
                Debug.LogError(
                    "CitizenSkinController: SkinnedMeshRenderer не найден!",
                    visual.GameObject
                );

                return;
            }

            Material[] materials = visual.SkinRenderer.sharedMaterials;

            foreach (int index in SkinMaterialSlots)
            {
                if (index < 0 || index >= materials.Length)
                {
                    Debug.LogWarning(
                        $"CitizenSkinController: слот кожи {index} отсутствует!",
                        visual.GameObject
                    );

                    continue;
                }

                Material material = materials[index];

                if (material == null)
                    continue;

                if (!material.HasProperty(HealthySkinColorId) ||
                    !material.HasProperty(DeadSkinColorId) ||
                    !material.HasProperty(DeathAmountId))
                {
                    Debug.LogWarning(
                        $"CitizenSkinController: материал {material.name} " +
                        $"в слоте {index} не содержит необходимых свойств SkinShader!",
                        visual.GameObject
                    );

                    continue;
                }

                var slot = new CitizenVisualInstance.SkinMaterialSlot
                {
                    Index = index,
                    PropertyBlock = new MaterialPropertyBlock(),

                    HealthySkinColor =
                        material.GetColor(HealthySkinColorId),

                    DeadSkinColor =
                        material.GetColor(DeadSkinColorId)
                };

                visual.SkinRenderer.GetPropertyBlock(
                    slot.PropertyBlock,
                    index
                );

                slot.PropertyBlock.SetColor(
                    HealthySkinColorId,
                    slot.HealthySkinColor
                );

                slot.PropertyBlock.SetColor(
                    DeadSkinColorId,
                    slot.DeadSkinColor
                );

                slot.PropertyBlock.SetFloat(
                    DeathAmountId,
                    0f
                );

                visual.SkinRenderer.SetPropertyBlock(
                    slot.PropertyBlock,
                    index
                );

                visual.SkinSlots.Add(slot);
            }

            if (visual.SkinSlots.Count == 0)
            {
                Debug.LogWarning(
                    "CitizenSkinController: не удалось инициализировать слоты кожи!",
                    visual.GameObject
                );
            }
        }

        public void SetDeathAmount(
            CitizenVisualInstance visual,
            float amount)
        {
            if (visual == null || visual.SkinRenderer == null)
                return;

            amount = Mathf.Clamp01(amount);

            foreach (var slot in visual.SkinSlots)
            {
                slot.PropertyBlock.SetFloat(
                    DeathAmountId,
                    amount
                );

                visual.SkinRenderer.SetPropertyBlock(
                    slot.PropertyBlock,
                    slot.Index
                );
            }
        }
        
        public void UpdateDeathAmount(CitizenVisualInstance visual, float amount)
        {
            if (visual == null)
                return;

            amount = Mathf.Clamp01(amount);

            if (Mathf.Approximately(visual.LastDeathAmount, amount))
                return;

            SetDeathAmount(visual, amount);
            visual.LastDeathAmount = amount;
        }

        public void ResetDeathAmount(CitizenVisualInstance visual)
        {
            SetDeathAmount(visual, 0f);
        }
    }
}
