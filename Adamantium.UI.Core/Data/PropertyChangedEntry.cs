using System.ComponentModel;

namespace Adamantium.UI.Core.Data;

/// <summary>A source's <c>PropertyChanged</c>, fanned out to the bindings that watch it.</summary>
internal sealed class PropertyChangedEntry : SharedSourceEntry
{
    private readonly INotifyPropertyChanged _source;

    public PropertyChangedEntry(INotifyPropertyChanged source)
    {
        _source = source;
        source.PropertyChanged += OnSourceChanged;
    }

    public override void Detach() => _source.PropertyChanged -= OnSourceChanged;

    // The source subscribed to, not the event's sender: a view-model forwarding its model's event, or raising it with no
    // sender, still speaks for itself.
    private void OnSourceChanged(object sender, PropertyChangedEventArgs e) =>
        Fire(_source, e, static (binding, s, args) => binding.OnSourcePropertyChanged(s, args));
}
