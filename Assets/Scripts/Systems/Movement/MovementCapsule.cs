using Components;
using Unity.Mathematics;

namespace Systems.Movement
{
    // Dimensions in metres, measured from the character's feet.
    public readonly struct MovementCapsule
    {
        public readonly float Radius;
        public readonly float Height;
        public readonly float GroundClearance;
        public readonly float ContactSkin;
        public float Diameter => 2f * Radius;

        private const float DefaultContactSkin = 0.02f;
        // Reference size for existing entrance authoring validation only.
        public static MovementCapsule Default => new MovementCapsule(0.3f, 1.8f, 0.05f, DefaultContactSkin);

        public static MovementCapsule FromBody(in CharacterBody body, float scale)
        {
            float size = math.abs(scale);
            return new MovementCapsule(body.MovementRadius * size, body.MovementHeight * size,
                body.GroundClearance * size, DefaultContactSkin);
        }

        public void Endpoints(float3 position, out float3 bottom, out float3 top)
        {
            bottom = position + math.up() * (Radius + GroundClearance);
            top = position + math.up() * (Height - Radius);
        }

        public MovementCapsule(float radius, float height, float groundClearance, float contactSkin)
        {
            Radius = radius;
            Height = height;
            GroundClearance = groundClearance;
            ContactSkin = contactSkin;
        }
    }
}
