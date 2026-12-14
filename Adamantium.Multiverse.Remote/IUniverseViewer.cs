using Adamantium.Mathematics;

namespace Adamantium.Multiverse.Remote;

/// <summary>What a universe host tells its viewer, not waiting for it.</summary>
public interface IUniverseViewer
{
    /// <summary>Told first, before any surface: the host's process and the GPU it draws on, which the viewer's must be to
    /// take its surfaces.</summary>
    void Greet(RemoteHello hello);

    /// <summary>Takes the frames of <paramref name="surface"/> from now on; it already holds one.</summary>
    void ShowSurface(RemoteSurface surface);

    /// <summary>Frame <paramref name="frame"/> was submitted; the surface says when it is drawn.</summary>
    void ShowFrame(ulong frame);

    /// <summary>The universe stopped: no frame comes any more.</summary>
    void EndUniverse();

    /// <summary>The cursor the universe asks for over its frames.</summary>
    void ShowCursor(OutputCursor cursor);

    /// <summary>Where the universe's focused text has its caret, in the surface's pixels: where the input method puts
    /// its windows.</summary>
    void ShowInputMethodCaret(Rectangle<float> caret);

    /// <summary>Whether the input method may compose for the universe: off while a field there takes a password.</summary>
    void EnableInputMethod(bool enabled);

    /// <summary>Holds the pointer for a drag the universe runs - hidden, pinned, its motion still given - taken at
    /// <paramref name="origin"/>, a point on the surface in its pixels; with false, lets go of it, the cursor back where
    /// it was taken.</summary>
    void HoldPointer(bool hold, Vector2F origin);
}
