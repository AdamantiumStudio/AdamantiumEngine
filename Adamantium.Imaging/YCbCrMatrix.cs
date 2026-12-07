namespace Adamantium.Imaging;

/// <summary>The matrix a picture's Y'CbCr values are made from its R'G'B' by, and turned back by: the standard of
/// television or video it follows.</summary>
public enum YCbCrMatrix
{
    /// <summary>ITU-R BT.601: standard-definition video, and JPEG.</summary>
    Bt601,

    /// <summary>ITU-R BT.709: high-definition video.</summary>
    Bt709,

    /// <summary>ITU-R BT.2020: ultra-high-definition video, of wide color.</summary>
    Bt2020
}
