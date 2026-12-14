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

        /// <summary>Text typed into the output: characters, as the keyboard layout and an input method made them.</summary>
        Text,

        /// <summary>An input method began composing text: shown where it will go, not yet typed.</summary>
        CompositionStarted,

        /// <summary>The text an input method composes changed.</summary>
        CompositionChanged,

        /// <summary>The input method stopped composing; what it commits comes as <see cref="Text"/>.</summary>
        CompositionEnded,
    }
}
