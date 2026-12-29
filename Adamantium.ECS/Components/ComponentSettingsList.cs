using System;
using Adamantium.Core.Collections;

namespace Adamantium.ECS.Components;

/// <summary>A list of settings a <see cref="ComponentSettings"/> has as a part: an item added, taken away or changed
/// counts as a change in the settings whose list it is.</summary>
public sealed class ComponentSettingsList<T> : TrackingCollection<T>, IComponentSettingsList where T : ComponentSettings
{
    internal event Action Changed;

    void IComponentSettingsList.CopyFrom(IComponentSettingsList other)
    {
        var list = (ComponentSettingsList<T>)other;
        while (Count > list.Count)
            RemoveAt(Count - 1);

        for (var i = 0; i < list.Count; i++)
        {
            if (i < Count)
                this[i].CopyFrom(list[i]);
            else
                Add(list[i].Copy());
        }
    }

    protected override void OnInsert(int index, ReadOnlySpan<T> range)
    {
        foreach (var item in range)
            item.Changed += NoteChanged;

        base.OnInsert(index, range);
        NoteChanged();
    }

    protected override void OnRemove(int index, ReadOnlySpan<T> range)
    {
        foreach (var item in range)
            item.Changed -= NoteChanged;

        base.OnRemove(index, range);
        NoteChanged();
    }

    protected override void OnSet(int index, T oldItem, T newItem)
    {
        oldItem.Changed -= NoteChanged;
        newItem.Changed += NoteChanged;
        base.OnSet(index, oldItem, newItem);
        NoteChanged();
    }

    protected override void OnMove(int from, int to, T item)
    {
        base.OnMove(from, to, item);
        NoteChanged();
    }

    protected override void OnClearing(ArraySegment<T> items)
    {
        foreach (var item in items)
            item.Changed -= NoteChanged;

        base.OnClearing(items);
    }

    protected override void OnCleared()
    {
        base.OnCleared();
        NoteChanged();
    }

    private void NoteChanged() => Changed?.Invoke();
}
