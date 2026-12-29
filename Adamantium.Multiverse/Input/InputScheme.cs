using System.Text.Json;

namespace Adamantium.Multiverse.Input;

/// <summary>
/// A control scheme (<c>.acontrols</c>), an asset of a content project: what a game's actions are on, by their full
/// names, in place of what the code puts them on. A map takes it whole (<see cref="InputActionMap.Scheme"/>); what the
/// player rebinds in the game stays over it. Written as <see cref="InputActions.SaveOverrides"/> writes rebindings.
/// </summary>
public sealed class InputScheme
{
    public const string Extension = ".acontrols";

    private readonly Dictionary<string, InputBinding[]> actions = new(StringComparer.Ordinal);

    /// <summary>The full names of the actions it puts on controls.</summary>
    public IReadOnlyCollection<string> Actions => actions.Keys;

    /// <summary>The scheme of <paramref name="map"/> as its actions are bound now.</summary>
    public static InputScheme Of(InputActionMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var scheme = new InputScheme();
        foreach (var action in map.Actions)
        {
            scheme.actions[action.FullName] = [.. action.Bindings];
        }

        return scheme;
    }

    /// <summary>What the action named <paramref name="fullName"/> is on; false when the scheme says nothing of
    /// it.</summary>
    public bool TryGet(string fullName, out IReadOnlyList<InputBinding> bindings)
    {
        var found = actions.TryGetValue(fullName, out var known);
        bindings = known;
        return found;
    }

    /// <summary>The scheme in the file at <paramref name="path"/>; see <see cref="Read(Stream)"/>.</summary>
    public static InputScheme Read(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    /// <summary>The scheme <paramref name="stream"/> holds; an <see cref="InvalidDataException"/> for what is none.
    /// </summary>
    public static InputScheme Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var scheme = new InputScheme();
        try
        {
            var data = JsonSerializer.Deserialize(stream, InputBindingsJson.Default.Loaded) ?? new();
            foreach (var (fullName, bindings) in data)
            {
                scheme.actions[fullName] = [.. (bindings ?? []).Select(binding => binding?.ToBinding()
                    ?? throw new FormatException($"A binding of '{fullName}' is empty."))];
            }
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            throw new InvalidDataException("This is not a control scheme: " + exception.Message, exception);
        }

        return scheme;
    }

    /// <summary>Writes the scheme to <paramref name="path"/>.</summary>
    public void Write(string path)
    {
        using var stream = File.Create(path);
        Write(stream);
    }

    /// <summary>Writes the scheme to <paramref name="stream"/>, its actions in order.</summary>
    public void Write(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var data = new SortedDictionary<string, InputBindingData[]>(StringComparer.Ordinal);
        foreach (var (fullName, bindings) in actions)
        {
            data[fullName] = [.. bindings.Select(InputBindingData.From)];
        }

        JsonSerializer.Serialize(stream, data, InputBindingsJson.Default.Saved);
    }
}
