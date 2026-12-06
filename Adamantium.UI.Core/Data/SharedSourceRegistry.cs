using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Adamantium.UI.Core.Data;

// Fans a shared source out to its bindings through one subscription per event - PropertyChanged, ErrorsChanged for a
// source that says what is wrong with its values, and CollectionChanged for a collection a path indexes; subscribers sit
// in a weak set, so add/remove is O(1) instead of rebuilding a multicast list, and a source never pins the elements bound
// to it. The subscription goes with the last binding that leaves.
internal static class SharedSourceRegistry
{
    // source (WEAK key -> the registry never pins a source) -> its single fan-out entry.
    private static readonly ConditionalWeakTable<INotifyPropertyChanged, PropertyChangedEntry> _bySource = new();
    private static readonly ConditionalWeakTable<INotifyDataErrorInfo, ErrorsChangedEntry> _byErrorSource = new();
    private static readonly ConditionalWeakTable<INotifyCollectionChanged, CollectionChangedEntry> _byItems = new();

    private static readonly object _tableGate = new();

    public static void Subscribe(INotifyPropertyChanged source, BindingExpression binding)
    {
        lock (_tableGate)
        {
            _bySource.GetValue(source, static s => new PropertyChangedEntry(s)).Add(binding);
        }
    }

    public static void Unsubscribe(INotifyPropertyChanged source, BindingExpression binding)
    {
        lock (_tableGate)
        {
            if (!_bySource.TryGetValue(source, out var entry) || !entry.Remove(binding))
            {
                return;
            }

            entry.Detach();
            _bySource.Remove(source);
        }
    }

    public static void SubscribeItems(INotifyCollectionChanged items, BindingExpression binding)
    {
        lock (_tableGate)
        {
            _byItems.GetValue(items, static s => new CollectionChangedEntry(s)).Add(binding);
        }
    }

    public static void UnsubscribeItems(INotifyCollectionChanged items, BindingExpression binding)
    {
        lock (_tableGate)
        {
            if (!_byItems.TryGetValue(items, out var entry) || !entry.Remove(binding))
            {
                return;
            }

            entry.Detach();
            _byItems.Remove(items);
        }
    }

    public static void SubscribeErrors(INotifyDataErrorInfo source, BindingExpression binding)
    {
        lock (_tableGate)
        {
            _byErrorSource.GetValue(source, static s => new ErrorsChangedEntry(s)).Add(binding);
        }
    }

    public static void UnsubscribeErrors(INotifyDataErrorInfo source, BindingExpression binding)
    {
        lock (_tableGate)
        {
            if (!_byErrorSource.TryGetValue(source, out var entry) || !entry.Remove(binding))
            {
                return;
            }

            entry.Detach();
            _byErrorSource.Remove(source);
        }
    }
}
