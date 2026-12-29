using System.Text.Json.Serialization;

namespace Adamantium.Multiverse.Input;

/// <summary>How the rebindings of <see cref="InputActions"/> are read and written, generated at build time.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, WriteIndented = true)]
[JsonSerializable(typeof(SortedDictionary<string, InputBindingData[]>), TypeInfoPropertyName = "Saved")]
[JsonSerializable(typeof(Dictionary<string, InputBindingData[]>), TypeInfoPropertyName = "Loaded")]
internal sealed partial class InputBindingsJson : JsonSerializerContext;
