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

    public bool IsListed(AudioTrack track) => Tracks?.Contains(track) == true;

    /// <summary>Takes <paramref name="track"/> off <see cref="Tracks"/>. The current one plays on to its end, and the list
    /// goes on from the track that took its place. Whether it was listed.</summary>
    public bool Remove(AudioTrack track) => Tracks?.Remove(track) == true;

    partial void OnTracksChanging(TrackingCollection<AudioTrack> value)
    {
        if (value != Tracks && Tracks is { } old)
            old.CollectionChanged -= OnListChanged;
    }

    // The numbers are still of the list left: the current track was listed there if it has one.
    partial void OnTracksChanged(TrackingCollection<AudioTrack> value)
    {
        if (value != null)
            value.CollectionChanged += OnListChanged;

        FindCurrent(wasListed: CurrentTrack != null && _numbers.ContainsKey(CurrentTrack));
        Shuffle();
        TellList();
        ForgetUnlisted();
        ReadInfo(value ?? []);
        TellCommands();
    }

    private void OnListChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (IsShuffled)
            UpdateShuffledOrder();
        else
            FollowCurrent(e);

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
        foreach (var track in Tracks ?? [])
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
        !_numbers.ContainsKey(track) && track != CurrentTrack && track != FailedTrack;

    private void ReadInfo(IEnumerable<AudioTrack> tracks)
    {
        foreach (var track in tracks)
        {
            if (_infos.ContainsKey(track) || _unreadable.Contains(track))
                continue;

            if (_context == null)
            {
                if (!track.IsLive)
                    ReadFileInfo(track);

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
                _infoReading = _infoReading.ContinueWith(_ => ReadFileInfo(track), TaskScheduler.Default);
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

        SoundInfo info = null;
        var isBroken = false;
        try
        {
            info = await SoundInfo.ReadAsync(track.Address, cancellation).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            isBroken = true;
        }
        catch (Exception)
        {
            // Out of reach, it may be there by the time it plays: nothing is known of it yet.
        }
        finally
        {
            _stationReads.Release();
        }

        Say(track, info, isBroken);
    }

    private void ReadFileInfo(AudioTrack track)
    {
        if (_isDisposed)
            return;

        SoundInfo info = null;
        var isBroken = false;
        try
        {
            info = SoundInfo.Read(track.Storage);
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
        if (IsShuffled && Tracks is { } tracks)
        {
            var others = tracks.ToList();
            var hasCurrent = CurrentTrack != null && others.Remove(CurrentTrack);
            var drawn = others.ToArray();
            _random.Shuffle(drawn);
            if (hasCurrent)
                _shuffled.Add(CurrentTrack);

            _shuffled.AddRange(drawn);
        }

        _currentAt = _isCurrentTakenOff ? 0 : IndexOf(GetOrder(), CurrentTrack);
    }

    private void UpdateShuffledOrder()
    {
        if (Tracks is not { } tracks)
        {
            _shuffled = [];
            _currentAt = _isCurrentTakenOff ? 0 : -1;
            return;
        }

        var unplaced = new Dictionary<AudioTrack, int>();
        foreach (var track in tracks)
        {
            unplaced[track] = unplaced.GetValueOrDefault(track) + 1;
        }

        var playingAt = _isCurrentTakenOff ? -1 : _currentAt;
        var keepsPlaying = playingAt >= 0 && playingAt < _shuffled.Count &&
                           unplaced.GetValueOrDefault(_shuffled[playingAt]) > 0;
        if (keepsPlaying)
            unplaced[_shuffled[playingAt]]--;

        var order = new List<AudioTrack>(tracks.Count);
        var currentAt = -1;
        for (var at = 0; at < _shuffled.Count; at++)
        {
            var track = _shuffled[at];
            if (at == _currentAt)
                currentAt = order.Count;

            if (at == playingAt && keepsPlaying)
            {
                order.Add(track);
            }
            else if (unplaced.GetValueOrDefault(track) > 0)
            {
                order.Add(track);
                unplaced[track]--;
            }
        }

        if (currentAt < 0 && _currentAt >= 0)
            currentAt = order.Count;

        if (playingAt >= 0 && !keepsPlaying)
            _isCurrentTakenOff = true;

        var after = _isCurrentTakenOff ? Math.Max(currentAt, 0) : currentAt + 1;
        foreach (var track in tracks)
        {
            if (unplaced.GetValueOrDefault(track) == 0)
                continue;

            order.Insert(_random.Next(after, order.Count + 1), track);
            unplaced[track]--;
        }

        _shuffled = order;
        _currentAt = currentAt;
    }

    private void FollowCurrent(NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewStartingIndex >= 0:
                FollowInserted(e.NewStartingIndex, e.NewItems.Count);
                break;
            case NotifyCollectionChangedAction.Remove when e.OldStartingIndex >= 0:
                FollowRemoved(e.OldStartingIndex, e.OldItems.Count);
                break;
            case NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Move
                when e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0:
                FollowRemoved(e.OldStartingIndex, e.OldItems.Count);
                FollowInserted(e.NewStartingIndex, e.NewItems.Count);
                break;
            default:
                FindCurrent(wasListed: CurrentTrack != null &&
                                       (_isCurrentTakenOff || _numbers.ContainsKey(CurrentTrack)));
                break;
        }
    }

    private void FollowInserted(int index, int count)
    {
        if (_isCurrentTakenOff || _currentAt < 0)
        {
            for (var at = index; at < index + count; at++)
            {
                if (CurrentTrack != null && Tracks[at] == CurrentTrack)
                {
                    _currentAt = at;
                    _isCurrentTakenOff = false;
                    return;
                }
            }
        }

        if (_currentAt >= 0 && (_isCurrentTakenOff ? index < _currentAt : index <= _currentAt))
            _currentAt += count;
    }

    private void FollowRemoved(int index, int count)
    {
        if (_currentAt < index)
            return;

        if (_currentAt >= index + count)
        {
            _currentAt -= count;
            return;
        }

        _currentAt = index;
        _isCurrentTakenOff = true;
    }

    private void FindCurrent(bool wasListed)
    {
        var at = IndexOf(GetOrder(), CurrentTrack);
        _isCurrentTakenOff = at < 0 && wasListed;
        _currentAt = at >= 0 ? at : _isCurrentTakenOff ? GetOrder().Count : -1;
    }

    private IReadOnlyList<AudioTrack> GetOrder() => IsShuffled ? _shuffled : Tracks ?? (IReadOnlyList<AudioTrack>)[];

    private int IndexAfterCurrent(bool wraps)
    {
        var count = GetOrder().Count;
        if (count == 0)
            return -1;

        var next = _isCurrentTakenOff ? _currentAt : _currentAt + 1;
        return next >= 0 && next < count ? next : wraps ? 0 : -1;
    }

    private int IndexBeforeCurrent() => _currentAt > 0 && _currentAt <= GetOrder().Count ? _currentAt - 1 : -1;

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
