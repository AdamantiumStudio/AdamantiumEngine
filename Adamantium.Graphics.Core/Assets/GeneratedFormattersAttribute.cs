using System;

namespace Adamantium.Graphics.Core.Assets;

/// <summary>Has a partial class filled, while the project is built, with the MessagePack formatters of
/// <see cref="Types"/> and of all they hold, and made their <c>IFormatterResolver</c>: nothing is left to make in code
/// at run time.</summary>
/// <param name="types">What is written and read.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class GeneratedFormattersAttribute(params Type[] types) : Attribute
{
    /// <summary>What is written and read.</summary>
    public Type[] Types { get; } = types;

    /// <summary>The formatters written by hand, for the types that have a form of their own.</summary>
    public Type[] WrittenByHand { get; set; } = [];
}
