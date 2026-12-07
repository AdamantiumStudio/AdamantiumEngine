using System;
using System.Collections.Generic;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Core.Controls;

/// <summary>
/// The framework's one store of visuals kept between visits (<c>x:KeepAlive</c>): parking, the key each waits under,
/// and the eviction that keeps it from being a leak. Callers differ only in the key they pass.
/// </summary>
public static class ParkedVisuals
{
    private static int _limit = 20;

    // By owner as well as content: a tab's header and body show the same view model, and keyed by content alone the
    // header was handed the whole page. By the part too, within one owner: a control's header and body presenters show
    // the same content as well, and each parks and takes only its own.
    private readonly record struct Slot(object Owner, object Key, string Part);

    private static readonly Dictionary<Slot, Entry> _kept = new();

    // Oldest first.
    private static readonly List<Slot> _evictable = [];

    /// <summary>How many <see cref="NavigationCacheMode.Enabled"/> visuals are kept before the oldest is let go;
    /// <see cref="NavigationCacheMode.Required"/> ones never count. Lowering it trims at once.</summary>
    public static int Limit
    {
        get => _limit;
        set
        {
            _limit = Math.Max(0, value);
            Evict();
        }
    }

    /// <summary>What the visual asked for, or <see cref="NavigationCacheMode.Disabled"/> when it asked for nothing.</summary>
    public static NavigationCacheMode ModeOf(IUIComponent visual) =>
        visual is IFundamentalUIComponent fundamental ? fundamental.KeepAlive : NavigationCacheMode.Disabled;

    /// <summary>True when this visual is worth keeping at all - the question every caller asks before letting go.</summary>
    public static bool ShouldKeep(IUIComponent visual) => ModeOf(visual) != NavigationCacheMode.Disabled;

    /// <summary>Parks <paramref name="root"/> under <paramref name="key"/>, letting go of another visual parked there
    /// before. Call before removing it, so the removal reads as "coming back"; the caller does the removing.
    /// <paramref name="part"/> names the part of the owner's template that parks it, which alone takes it back.</summary>
    public static void Keep(object owner, object key, IUIComponent root, TemplateResult built = null, DataTemplate template = null,
        Mathematics.Size<double> hostSize = default, string part = null)
    {
        if (owner == null || key == null || root == null) return;

        // What the world looked like when it left, so the return asks one question instead of revalidating every node.
        var world = new World(root.RootVisual, Core.Resources.ThemeManager.Version,
            Core.Resources.ThemeManager.PaletteVersion);

        var slot = new Slot(owner, key, part);
        if (_kept.TryGetValue(slot, out var replaced) && !ReferenceEquals(replaced.Root, root))
        {
            EndPark(replaced);
        }

        ParkedSubtree.Park(root);
        _kept[slot] = new Entry(root, built, template, ModeOf(root), hostSize, world);

        _evictable.Remove(slot);
        if (ModeOf(root) != NavigationCacheMode.Required)
        {
            _evictable.Add(slot);
            Evict();
        }
    }

    /// <summary>Takes the visual kept under <paramref name="key"/>, if any, whichever part parked it. Not unparked here:
    /// attach it first, then <see cref="ParkedSubtree.Unpark"/>.</summary>
    public static bool TryTake(object owner, object key, IUIComponent host, out IUIComponent root, out TemplateResult built,
        out DataTemplate template, out Mathematics.Size<double> hostSize)
    {
        root = null;
        built = null;
        template = null;
        hostSize = default;

        return TryFind(owner, key, out var slot) &&
               TryTake(slot, host, out root, out built, out template, out hostSize);
    }

    /// <summary>Takes the visual <paramref name="part"/> of the owner's template kept under <paramref name="key"/>, if
    /// any - another part's is left where it waits.</summary>
    public static bool TryTake(object owner, object key, string part, IUIComponent host, out IUIComponent root,
        out TemplateResult built, out DataTemplate template, out Mathematics.Size<double> hostSize)
    {
        root = null;
        built = null;
        template = null;
        hostSize = default;

        return owner != null && key != null &&
               TryTake(new Slot(owner, key, part), host, out root, out built, out template, out hostSize);
    }

    /// <summary>Whether <paramref name="part"/> of the owner's template keeps something under <paramref name="key"/>.</summary>
    public static bool Holds(object owner, object key, string part) =>
        owner != null && key != null && _kept.ContainsKey(new Slot(owner, key, part));

    /// <summary>Whether something is kept under <paramref name="key"/> for <paramref name="owner"/>, by any part.</summary>
    public static bool Holds(object owner, object key) => TryFind(owner, key, out _);

    private static bool TryFind(object owner, object key, out Slot found)
    {
        found = default;
        if (owner == null || key == null)
        {
            return false;
        }

        foreach (var slot in _kept.Keys)
        {
            if (ReferenceEquals(slot.Owner, owner) && Equals(slot.Key, key))
            {
                found = slot;
                return true;
            }
        }

        return false;
    }

    private static bool TryTake(Slot slot, IUIComponent host, out IUIComponent root, out TemplateResult built,
        out DataTemplate template, out Mathematics.Size<double> hostSize)
    {
        root = null;
        built = null;
        template = null;
        hostSize = default;

        if (!_kept.Remove(slot, out var entry))
        {
            return false;
        }

        _evictable.Remove(slot);
        root = entry.Root;
        built = entry.Built;
        template = entry.Template;
        hostSize = entry.HostSize;

        // Against the host's window: a parked root is out of the tree, and its own RootVisual is null.
        var now = new World(host?.RootVisual, Core.Resources.ThemeManager.Version,
            Core.Resources.ThemeManager.PaletteVersion);
        IsUnchanged = entry.World == now;
        return true;
    }

    /// <summary>Whether the visual the last
    /// <see cref="TryTake(object, object, IUIComponent, out IUIComponent, out TemplateResult, out DataTemplate, out Mathematics.Size{double})"/>
    /// handed back comes home to the same window and theme it
    /// left. Read straight after taking it, before it is attached.</summary>
    public static bool IsUnchanged { get; private set; }

    /// <summary>Lets go, whatever their mode, of the visuals <paramref name="owner"/> kept for content it no longer
    /// <paramref name="holds"/> - a closed tab: nothing will come back for them. Built ones are discarded; a control's
    /// own content element only stops being parked, and goes with that control.</summary>
    public static void ReleaseAbsent(object owner, Predicate<object> holds) =>
        Release(slot => ReferenceEquals(slot.Owner, owner) && !holds(slot.Key));

    /// <summary>Lets go of what <paramref name="owner"/> kept under <paramref name="key"/>, by any part: the owner shows
    /// that content itself now, and nothing will come back for it there. A built one is discarded; a control's own
    /// content element only stops being parked.</summary>
    public static void Release(object owner, object key) =>
        Release(slot => ReferenceEquals(slot.Owner, owner) && Equals(slot.Key, key));

    private static void Release(Predicate<Slot> which)
    {
        List<Slot> gone = null;
        foreach (var slot in _kept.Keys)
        {
            if (which(slot))
            {
                (gone ??= []).Add(slot);
            }
        }

        if (gone == null)
        {
            return;
        }

        foreach (var slot in gone)
        {
            _kept.Remove(slot, out var entry);
            _evictable.Remove(slot);
            EndPark(entry);
        }
    }

    /// <summary>Stops keeping <paramref name="element"/>, kept as itself - a control's content element, parked while a
    /// host showed something else - now that the control was given other content: wherever it waited, it is only no
    /// longer parked, for whoever gave it to show again.</summary>
    public static void Forget(IUIComponent element)
    {
        if (element is not { IsParked: true }) return;

        List<Slot> gone = null;
        foreach (var (slot, entry) in _kept)
        {
            if (ReferenceEquals(entry.Root, element) && ReferenceEquals(slot.Key, element))
            {
                (gone ??= []).Add(slot);
            }
        }

        if (gone == null) return;

        foreach (var slot in gone)
        {
            _kept.Remove(slot);
            _evictable.Remove(slot);
        }

        ParkedSubtree.Revalidate(element);
    }

    // A control's own content element - a tab's page while its tab is not shown - is that control's: it may take it to
    // another strip, or the application may show it elsewhere, so ending the park only drops the mark and the element
    // goes with its control. Anything else was built to be kept here and goes now.
    private static void EndPark(Entry entry)
    {
        if (ContentControl.IsLentContent(entry.Root))
        {
            ParkedSubtree.Revalidate(entry.Root);
        }
        else
        {
            ParkedSubtree.Discard(entry.Root);
        }

        entry.Built?.Destroy();
    }

    /// <summary>Files everything kept under <paramref name="from"/> under <paramref name="to"/> instead: a view taken up
    /// by another host than the one that built it hands its parts to that host, and a presenter among those parts keeps
    /// what it parked under its templated parent.</summary>
    public static void MoveOwner(object from, object to)
    {
        if (from == null || to == null || ReferenceEquals(from, to))
        {
            return;
        }

        List<Slot> moving = null;
        foreach (var slot in _kept.Keys)
        {
            if (ReferenceEquals(slot.Owner, from))
            {
                (moving ??= []).Add(slot);
            }
        }

        if (moving == null)
        {
            return;
        }

        foreach (var slot in moving)
        {
            _kept.Remove(slot, out var entry);
            var moved = new Slot(to, slot.Key, slot.Part);

            // What the new owner parked there itself is let go, as a park over it would.
            if (_kept.Remove(moved, out var replaced))
            {
                _evictable.Remove(moved);
                if (!ReferenceEquals(replaced.Root, entry.Root))
                {
                    EndPark(replaced);
                }
            }

            _kept[moved] = entry;

            var at = _evictable.IndexOf(slot);
            if (at >= 0)
            {
                _evictable[at] = moved;
            }
        }
    }

    static ParkedVisuals()
    {
        DiscardedVisuals.Discarded += ReleaseOwnedByReleased;
    }

    // An owner released for good takes what it kept with it: nothing can ask for those by that owner again. They stayed
    // until evicted - a page kept as Required for ever - so a closed window's kept pages outlived it.
    private static void ReleaseOwnedByReleased(ReadOnlySpan<IFundamentalUIComponent> gone)
    {
        if (_kept.Count == 0) return;

        var owners = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var slot in _kept.Keys) owners.Add(slot.Owner);

        HashSet<object> released = null;
        foreach (var component in gone)
        {
            if (owners.Contains(component)) (released ??= new HashSet<object>(ReferenceEqualityComparer.Instance)).Add(component);
        }

        if (released != null) Release(slot => released.Contains(slot.Owner));
    }

    /// <summary>Discards everything kept. For app shutdown and for tests, which must not inherit another test's cache.</summary>
    public static void Clear()
    {
        foreach (var entry in _kept.Values)
        {
            ParkedSubtree.Discard(entry.Root);
            entry.Built?.Destroy();
        }

        _kept.Clear();
        _evictable.Clear();
    }

    private static void Evict()
    {
        while (_evictable.Count > Limit)
        {
            var oldest = _evictable[0];
            _evictable.RemoveAt(0);
            if (_kept.Remove(oldest, out var entry))
            {
                EndPark(entry);
            }
        }
    }

    private readonly record struct Entry(IUIComponent Root, TemplateResult Built, DataTemplate Template,
        NavigationCacheMode Mode, Mathematics.Size<double> HostSize, World World);

    // PaletteVersion too: a variant switch recolors brushes without moving ThemeVersion, and a parked subtree cannot hear it.
    private readonly record struct World(IRootVisualComponent RootVisual, int ThemeVersion, int PaletteVersion);
}
