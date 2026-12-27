using Microsoft.CodeAnalysis;

namespace Adamantium.MessagePack.Generators;

/// <summary>A public property or field written under its name.</summary>
internal sealed record WrittenMember(string Name, ITypeSymbol Type);
