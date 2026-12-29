// Drawing in front of the surface lain on, shared by the effects that draw lines over what they are the lines of.

// A position on the screen drawn a share of its distance nearer the eye: lines lying on a surface in front of it rather than
// in and out. A depth bias would not do: it moves triangles, never lines.
float4 TowardEye(float4 position, float share)
{
    // The depth being reversed, the near plane at 1, z/w goes up by about z/w times the share. Never pushed out past the
    // near plane - at z = w - if it was inside.
    float pushed = position.z + position.z * share;
    position.z = position.z <= position.w ? min(pushed, position.w) : pushed;
    return position;
}
