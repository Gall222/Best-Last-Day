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

        public static MovementCapsule Default => new MovementCapsule(0.3f, 1.8f, 0.05f, 0.02f);

        public MovementCapsule(float radius, float height, float groundClearance, float contactSkin)
        {
            Radius = radius;
            Height = height;
            GroundClearance = groundClearance;
            ContactSkin = contactSkin;
        }
    }
}
