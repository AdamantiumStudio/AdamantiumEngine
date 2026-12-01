using System.Collections.Specialized;
using Adamantium.Core.Collections;

namespace Adamantium.Pulsar;

public sealed partial class AudioPlayer
{
    /// <summary>What it read of the track; null until read, or where it can not be.</summary>
    public SoundInfo InfoOf(AudioTrack track) => track != null && _infos.TryGetValue(track, out var info) ? info : null;

    /// <summary>It is no sound file, or one that can not be read: it is passed by.</summary>
    public bool CannotRead(AudioTrack track) => track != null && _unreadable.Contains(track);

    /// <summary>Its place in the list, from 1; 0 out of it.</summary>
    public int NumberOf(AudioTrack track) => track != null && _numbers.TryGetValue(track, out var number) ? number : 0;

    /// <summary>Of a file, the title of its tags; of a station, the name it was given, or else the one it says - the song
    /// of an Ogg station's tags is its <see cref="StreamTitle"/>. Its name until read; null of none.</summary>
    public string TitleOf(AudioTrack track) => track switch
    {
        null => null,
        { IsLive: true, IsNamed: true } => track.Name,
        { IsLive: true } => InfoOf(track)?.Station ?? track.Name,
        _ => InfoOf(track)?.Tags.Title ?? track.Name,
    };

    public bool IsListed(AudioTrack track) => _tracks?.Contains(track) == true;

    /// <summary>Takes <paramref name="track"/> off <see cref="Tracks"/>. The current one plays on to its end, and the list
    /// goes on from the track that took its place. Whether it was listed.</summary>
    public bool Remove(AudioTrack track) => _tracks?.Remove(track) == true;

    private void UseTracks(TrackingCollection<AudioTrack> tracks)
    {
        var old = _tracks;
        if (tracks == old)
            return;

        if (old != null)
            old.CollectionChanged -= OnTracksChanged;

        _tracks = tracks;
        if (tracks != null)
            tracks.CollectionChanged += OnTracksChanged;

        Raise(nameof(Tracks));
        var current = _currentTrack;
        KnowTakenOff(current != null && !IsListed(current) && old != null && old.Contains(current), -1);
        Shuffle();
        TellList();
        ForgetUnlisted();
        ReadInfo(tracks ?? []);
        TellCommands();
    }

    private void OnTracksChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        var current = _currentTrack;
        if (current == null || IsListed(current))
            KnowTakenOff(false, -1);
        else if (e.OldItems?.Contains(current) == true)
            KnowTakenOff(true, e.Action == NotifyCollectionChangedAction.Remove ? e.OldStartingIndex : -1);

        KeepShuffledOrder();
        TellList();
        if (e.OldItems != null || e.Action == NotifyCollectionChangedAction.Reset)
            ForgetUnlisted();

        if (e.NewItems != null)
            ReadInfo(e.NewItems.OfType<AudioTrack>());

        TellCommands();
    }

    private void TellList()
    {
        _numbers.Clear();
        _listed.Clear();
        var number = 0;
        var stations = 0;
        var total = TimeSpan.Zero;
        foreach (var track in _tracks ?? [])
        {
            _numbers[track] = ++number;
            _listed[track] = _listed.GetValueOrDefault(track) + 1;
            total += InfoOf(track)?.Duration ?? TimeSpan.Zero;
            stations += track.IsLive ? 1 : 0;
        }

        TrackCount = number;
        StationCount = stations;
        TotalDuration = total;
        TrackInfoChanged?.Invoke(this, null);
    }

    private void Know(AudioTrack track, SoundInfo info)
    {
        var wasUnreadable = _unreadable.Remove(track);
        if (!_infos.TryAdd(track, info))
        {
            if (wasUnreadable)
                TrackInfoChanged?.Invoke(this, track);

            return;
        }

        if (_listed.TryGetValue(track, out var times))
            TotalDuration += info.Duration * times;

        TrackInfoChanged?.Invoke(this, track);
        TellTitles();
    }

    private void KnowUnreadable(AudioTrack track)
    {
        if (_unreadable.Add(track))
            TrackInfoChanged?.Invoke(this, track);
    }

    private void ForgetUnlisted()
    {
        foreach (var track in _infos.Keys.Where(IsForgotten).ToList())
        {
            _infos.Remove(track);
        }

        _unreadable.RemoveWhere(IsForgotten);
    }

    private bool WasJustTakenOff(AudioTrack track) =>
        !IsListed(track) && (_isCurrentTakenOff || _numbers.ContainsKey(track));

    private bool IsForgotten(AudioTrack track) =>
        !_numbers.ContainsKey(track) && track != _currentTrack && track != FailedTrack;

    private void ReadInfo(IEnumerable<AudioTrack> tracks)
    {
        foreach (var track in tracks)
        {
            if (_infos.ContainsKey(track) || _unreadable.Contains(track))
                continue;

            if (_context == null)
            {
                if (!track.IsLive)
                    ReadInfo(track);

                continue;
            }

            if (!_beingRead.Add(track))
                continue;

            if (track.IsLive)
            {
                var cancellation = _stationReading.Token;
                Task.Run(() => ReadStationAsync(track, cancellation), CancellationToken.None);
            }
            else
            {
                _infoReading = _infoReading.ContinueWith(_ => ReadInfo(track), TaskScheduler.Default);
            }
        }
    }

    private async Task ReadStationAsync(AudioTrack track, CancellationToken cancellation)
    {
        try
        {
            await _stationReads.WaitAsync(cancellation).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Say(track, null, isBroken: false);
            return;
        }

        try
        {
            ReadInfo(track, cancellation);
        }
        finally
        {
            _stationReads.Release();
        }
    }

    private void ReadInfo(AudioTrack track, CancellationToken cancellation = default)
    {
        if (_isDisposed)
            return;

        SoundInfo info = null;
        var isBroken = false;
        try
        {
            info = track.IsLive ? SoundInfo.Read(track.Address, cancellation) : SoundInfo.Read(track.Storage);
        }
        catch (Exception e) when (track.IsLive && e is not InvalidDataException)
        {
        }
        catch (Exception)
        {
            isBroken = true;
        }

        Say(track, info, isBroken);
    }

    private void Say(AudioTrack track, SoundInfo info, bool isBroken)
    {
        if (_context != null)
            _context.Post(_ => Tell(track, info, isBroken), null);
        else
            Tell(track, info, isBroken);
    }

    private void Tell(AudioTrack track, SoundInfo info, bool isBroken)
    {
        _beingRead.Remove(track);
        if (IsForgotten(track))
            return;

        if (info != null)
            Know(track, info);
        else if (isBroken)
            KnowUnreadable(track);
    }

    private void Shuffle()
    {
        _shuffled = [];
        if (IsShuffled && _tracks is { } tracks)
        {
            var others = tracks.Where(track => track != _currentTrack).ToArray();
            _random.Shuffle(others);
            if (_currentTrack != null && tracks.Contains(_currentTrack))
                _shuffled.Add(_currentTrack);

            _shuffled.AddRange(others);
        }

        if (_isCurrentTakenOff)
        {
            var order = GetOrder();
            _takenOffBefore = null;
            _takenOffAfter = order.Count > 0 ? order[0] : null;
        }
    }

    private void KeepShuffledOrder()
    {
        if (!IsShuffled || _tracks is not { } tracks)
        {
            _shuffled = [];
            return;
        }

        var unplaced = new Dictionary<AudioTrack, int>();
        foreach (var track in tracks)
        {
            unplaced[track] = unplaced.GetValueOrDefault(track) + 1;
        }

        var kept = new List<AudioTrack>(tracks.Count);
        foreach (var track in _shuffled)
        {
            if (unplaced.GetValueOrDefault(track) > 0)
            {
                kept.Add(track);
                unplaced[track]--;
            }
        }

        var after = IndexOf(kept, _currentTrack) + 1;
        if (after == 0 && WasTakenOff(_currentTrack))
        {
            var next = IndexOf(kept, _takenOffAfter);
            after = next >= 0 ? next + 1 : kept.Count;
        }

        foreach (var track in tracks)
        {
            if (unplaced.GetValueOrDefault(track) == 0)
                continue;

            kept.Insert(_random.Next(after, kept.Count + 1), track);
            unplaced[track]--;
        }

        _shuffled = kept;
    }

    private IReadOnlyList<AudioTrack> GetOrder() => IsShuffled ? _shuffled : _tracks ?? (IReadOnlyList<AudioTrack>)[];

    private AudioTrack TrackAfter(AudioTrack track, bool wraps)
    {
        var order = GetOrder();
        if (order.Count == 0)
            return null;

        if (WasTakenOff(track))
            return IsListed(_takenOffAfter) ? _takenOffAfter : wraps ? order[0] : null;

        var index = track == null ? -1 : IndexOf(order, track);
        return index + 1 < order.Count ? order[index + 1] : wraps ? order[0] : null;
    }

    private AudioTrack TrackBefore(AudioTrack track)
    {
        if (WasTakenOff(track))
            return IsListed(_takenOffBefore) ? _takenOffBefore : null;

        var order = GetOrder();
        var index = track == null ? -1 : IndexOf(order, track);
        return index > 0 ? order[index - 1] : null;
    }

    private bool WasTakenOff(AudioTrack track) => _isCurrentTakenOff && track == _currentTrack;

    private void KnowTakenOff(bool isTakenOff, int wasAt)
    {
        _isCurrentTakenOff = isTakenOff;
        _takenOffBefore = null;
        _takenOffAfter = null;
        if (!isTakenOff)
            return;

        if (IsShuffled)
        {
            var at = IndexOf(_shuffled, _currentTrack);
            _takenOffBefore = FindListedInShuffled(at, -1);
            _takenOffAfter = FindListedInShuffled(at, 1);
            return;
        }

        var tracks = _tracks;
        if (tracks == null)
            return;

        if (wasAt > 0 && wasAt <= tracks.Count)
            _takenOffBefore = tracks[wasAt - 1];

        if (wasAt >= 0 && wasAt < tracks.Count)
            _takenOffAfter = tracks[wasAt];
    }

    private AudioTrack FindListedInShuffled(int from, int step)
    {
        if (from < 0)
            return null;

        for (var at = from + step; at >= 0 && at < _shuffled.Count; at += step)
        {
            if (IsListed(_shuffled[at]))
                return _shuffled[at];
        }

        return null;
    }

    private static int IndexOf(IReadOnlyList<AudioTrack> order, AudioTrack track)
    {
        for (var index = 0; index < order.Count; index++)
        {
            if (order[index] == track)
                return index;
        }

        return -1;
    }
}
