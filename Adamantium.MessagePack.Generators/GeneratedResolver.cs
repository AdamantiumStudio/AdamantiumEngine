using Adamantium.MVVM.Generators;

namespace Adamantium.MessagePack.Generators;

/// <summary>The file written for one resolver, and what is wrong with the types it is to serve.</summary>
internal sealed record GeneratedResolver(string FileName, string Source, EquatableArray<DiagnosticInfo> Problems);
