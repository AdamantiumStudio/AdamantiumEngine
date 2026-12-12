namespace Adamantium.Multiverse.Input
{
    public enum InputType
    {
        Up,
        Down,
        Wheel,
        RawDelta,

        /// <summary>The pointer moved over the output, or held by it.</summary>
        Move,

        /// <summary>The pointer is no longer over the output, nor held by it.</summary>
        Leave,
    }
}
