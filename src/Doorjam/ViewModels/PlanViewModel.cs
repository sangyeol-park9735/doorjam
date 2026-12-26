using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Doorjam.ViewModels;

/// <summary>A finished run to measure against.</summary>
public sealed record Earlier(Layout Room, IReadOnlyList<int> InsideAt, float Seconds, int Trapped);

/// <summary>
/// The room on the table. Every edit starts a new run; Tick does a few milliseconds of it at a time,
/// so the plan stays under the finger while the answer catches up.
/// </summary>
public sealed partial class PlanViewModel : ObservableObject
{
    private Layout _room;
    private Crowd _run;
    private float _time;
    private bool _playing = true, _byHand;
    private Search? _search;
    private Change? _best;
    private int _picked = -1, _pickedDoor = -1;
    private string _shared = "";

    public PlanViewModel(Layout? room)
    {
        _room = room ?? Layout.Dinner();
        _run = new Crowd(_room);
    }

    /// <summary>Something on the plan changed and it needs drawing again.</summary>
    public event Action? Drawn;
    public event Action? RoomChanged;

    public Layout Room => _room;
    public Crowd Run => _run;
    public Earlier? Before { get; private set; }
    public Search? Searching => _search is { Done: false } ? _search : null;
    public Change? Best => _best;

    // Playback

    public float Time { get => _time; set { _time = Math.Clamp(value, 0, End); Shown(); } }
    public float End => Math.Max(_run.Done ? _run.LastOut + 1.5f : _run.Time, .1f);
    public bool Playing { get => _playing; set { if (SetProperty(ref _playing, value)) OnPropertyChanged(nameof(PlayWord)); } }
    public string PlayWord => _playing ? "Pause" : _time >= End - .05f && _run.Done ? "Ring the bell again" : "Ring the bell";

    [RelayCommand]
    private void Play()
    {
        if (!Playing && _run.Done && _time >= End - .05f) _time = 0;
        Playing = !Playing;
        Shown();
    }

    public void Tick(double seconds)
    {
        var wasDone = _run.Done;
        if (!wasDone)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!_run.Done && clock.Elapsed.TotalMilliseconds < 16) _run.Step();
            if (_run.Done) Finished();
        }
        else if (_search is { Done: false } s)
        {
            // Once the people have stopped moving there is more of each frame to spare.
            var was = s.TryingWords;
            s.Work(_playing ? 20 : 28);
            _best = s.Best;
            if (was != s.TryingWords || s.Done)
            {
                Ideas();
                Drawn?.Invoke();
            }
        }

        if (!_playing || _byHand) { if (!wasDone) Drawn?.Invoke(); return; }
        _time += (float)seconds * 2.0f; // twice as fast as life
        if (_time > End)
        {
            _time = End;
            if (_run.Done) Playing = false;
        }

        Shown();
    }

    private void Finished()
    {
        Numbers();
        Drawn?.Invoke();
    }

    private void Shown()
    {
        OnPropertyChanged(nameof(Clock));
        OnPropertyChanged(nameof(PlayWord));
        Drawn?.Invoke();
    }

    public string Clock => $"{_time:0.0} s";

    // Changing the room

    /// <summary>Holds the clock while something is being dragged.</summary>
    public void Hold(bool on)
    {
        _byHand = on;
        if (on) return;
        RoomChanged?.Invoke();
        if (_run.Frames.Count > 0) { _time = 0; Playing = true; }
        Shown();
    }

    public void Change(Layout room, bool still = false)
    {
        if (Before is null && _run.Done) KeepBefore();
        _room = room.Fit();
        _run = new Crowd(_room);
        _search = null;
        _best = null;
        _shared = "";
        if (!_byHand)
        {
            RoomChanged?.Invoke();
            _time = 0;
            if (!still) Playing = true;
        }
        else _time = 0;
        Everything();
    }

    public void Open(Layout room)
    {
        Before = null;
        _picked = _pickedDoor = -1;
        _run = new Crowd(room);
        _room = room.Fit();
        Before = null;
        _search = null;
        _best = null;
        _time = 0;
        _run = new Crowd(_room);
        Playing = true;
        RoomChanged?.Invoke();
        Everything();
    }

    private void KeepBefore() => Before = new(_room, [.. _run.InsideAt], _run.LastOut, _run.Trapped);

    [RelayCommand]
    private void StartFromHere() { if (_run.Done) KeepBefore(); Everything(); }

    [RelayCommand]
    private void GoBack() { if (Before is { } b) { _picked = _pickedDoor = -1; var room = b.Room; Before = null; Open(room); } }

    // Numbers

    public string Seconds => !_run.Done ? "…" : _run.Trapped > 0 ? "Stuck" : $"{_run.LastOut:0}";
    public string SecondsWords => !_run.Done ? "counting" : _run.Trapped > 0 ? People(_run.Trapped) + " can't get out. Something is in the way." : "seconds until the room is empty";
    public string Versus
    {
        get
        {
            if (Before is not { } b || !_run.Done || _run.Trapped > 0 || b.Trapped > 0) return "";
            var d = (int)MathF.Round(b.Seconds) - (int)MathF.Round(_run.LastOut);
            return d == 0 ? $"Same as before, {b.Seconds:0} s" : d > 0 ? $"{d} s sooner than before" : $"{-d} s later than before";
        }
    }

    public bool Sooner => Before is { } b && _run.Done && _run.LastOut < b.Seconds;
    public bool HasBefore => Before is not null;
    public string Detail
    {
        get
        {
            if (!_run.Done || _run.Trapped > 0) return "";
            var used = string.Join(", ", _run.OutBy.Select((n, i) => (n, i)).Where(p => _room.Doors[p.i].Open).Select(p => $"{p.n} by {DoorName(p.i)}"));
            return $"{used}. The average person lost {_run.Late.Average():0} s standing in a queue.";
        }
    }

    public static string DoorName(int i) => i == 0 ? "the main door" : $"door {i + 1}";
    private static string People(int n) => n == 1 ? "1 person" : $"{n} people";

    // Sliders

    public double Guests { get => _room.People; set { if ((int)value != _room.People) Change(_room with { People = (int)value }); } }
    public string GuestsWord => People(_room.People);
    public double Know { get => _room.Know * 100; set { if (Math.Abs(value / 100 - _room.Know) > .004) Change(_room with { Know = value / 100 }); } }
    public string KnowWord => _room.Know >= .995 ? "Everyone will use any door" : _room.Know < .005 ? "Everyone leaves the way they came" : $"{_room.Know * 100:0}% will use another door";
    public double Wide { get => _room.W; set { if (Math.Abs(value - _room.W) > .04) Change(_room with { W = value }); } }
    public double Deep { get => _room.H; set { if (Math.Abs(value - _room.H) > .04) Change(_room with { H = value }); } }
    public string SizeWord => $"{_room.W:0.0} × {_room.H:0.0} m";

    // The thing or door in hand

    public int Picked => _picked;
    public int PickedDoor => _pickedDoor;
    public bool HasThing => _picked >= 0;
    public bool HasDoor => _pickedDoor >= 0;
    public bool HasNothing => !HasThing && !HasDoor;

    public void Pick(int thing, int door)
    {
        (_picked, _pickedDoor) = (thing, door);
        Everything();
    }

    public string PickedName => _picked >= 0
        ? _room.Things[_picked] switch
        {
            { Kind: Kind.Round } t => $"Round table, {t.W:0.0} m across",
            { Kind: Kind.Pillar } t => $"Pillar, {t.W:0.0} m across",
            { Kind: Kind.Wall } t => $"Wall, {Math.Max(t.W, t.H):0.0} m long",
            var t => $"Table, {t.W:0.0} × {t.H:0.0} m",
        }
        : _pickedDoor >= 0 ? (_pickedDoor == 0 ? "Main door" : $"Door {_pickedDoor + 1}") : "";

    public double DoorWidth { get => HasDoor ? _room.Doors[_pickedDoor].Width : 1; set { if (HasDoor && Math.Abs(value - _room.Doors[_pickedDoor].Width) > .004) SetDoor(_room.Doors[_pickedDoor] with { Width = value }); } }
    public string DoorWidthWord => HasDoor ? $"{_room.Doors[_pickedDoor].Width * 100:0} cm wide" : "";
    public bool DoorOpen { get => HasDoor && _room.Doors[_pickedDoor].Open; set { if (HasDoor && value != _room.Doors[_pickedDoor].Open) SetDoor(_room.Doors[_pickedDoor] with { Open = value }); } }

    private void SetDoor(Door d) => Change(_room with { Doors = _room.Doors.SetItem(_pickedDoor, d) });

    [RelayCommand]
    private void Turn() { if (HasThing) Change(_room with { Things = _room.Things.SetItem(_picked, _room.Things[_picked].Turned()) }); }

    [RelayCommand]
    private void Remove()
    {
        var (t, d) = (_picked, _pickedDoor);
        if (d >= 0 && _room.Doors.Length < 2) return;
        _picked = _pickedDoor = -1;
        if (t >= 0) Change(_room with { Things = _room.Things.RemoveAt(t) });
        else if (d >= 0) Change(_room with { Doors = _room.Doors.RemoveAt(d) });
    }

    [RelayCommand]
    private void Add(string what)
    {
        if (what == "door")
        {
            if (_room.Doors.Length >= 6) return;
            // The wall with the fewest doors, longest first.
            var side = Enum.GetValues<Side>().OrderBy(s => _room.Doors.Count(d => d.Side == s)).ThenByDescending(_room.SideLength).First();
            _picked = -1;
            _pickedDoor = _room.Doors.Length;
            Change(_room with { Doors = _room.Doors.Add(new(side, _room.SideLength(side) / 2, .9)) });
            return;
        }

        if (_room.Things.Length >= 60) return;
        Thing thing = what switch
        {
            "round" => new(Kind.Round, 0, 0, 1.6, 1.6), "pillar" => new(Kind.Pillar, 0, 0, .5, .5),
            "wall" => new(Kind.Wall, 0, 0, 2, .15), _ => new(Kind.Table, 0, 0, 1.8, .8),
        };
        var spot = (X: _room.W / 2, Y: _room.H / 2);
        var found = false;
        for (var r = 0.0; r < Math.Max(_room.W, _room.H) && !found; r += .4)
            for (var a = 0; a < 16 && !found; a++)
            {
                var at = thing with { X = _room.W / 2 + Math.Cos(a * Math.Tau / 16) * r, Y = _room.H / 2 + Math.Sin(a * Math.Tau / 16) * r };
                if (Search.Allowed(_room, -1, at)) (spot, found) = ((at.X, at.Y), true);
            }

        (_picked, _pickedDoor) = (_room.Things.Length, -1);
        Change(_room with { Things = _room.Things.Add(thing with { X = spot.X, Y = spot.Y }) });
    }

    // One change

    public bool CanSearch => _search is null;
    public string SearchWord => _search switch
    {
        null => "",
        { Checking: true } s => $"Checking the best ones again: {s.TryingWords}",
        { Done: false } s => $"Trying {s.Tried} of {s.Total}: {s.TryingWords}",
        _ when _best is null => "No single change makes a clear difference. This room is already about as good as one move can make it.",
        _ => "",
    };
    public string BestWord => _best is { } b ? b.Text : "";
    public string BestNumbers => _best is { } b ? $"{_search!.Base:0} s becomes {b.Seconds:0} s, averaged over {Search.Runs} runs" : "";
    public bool HasBest => _best is not null;
    public bool IdeaReady => _best is not null && _search is { Done: true };
    public string NextBest => _search is { Done: true } s ? string.Join("\n", s.Ranked.Skip(1).Take(2).Select(r => $"{r.Text}: {r.Seconds:0} s")) : "";
    public bool HasNextBest => NextBest.Length > 0;

    [RelayCommand]
    private void Find()
    {
        _search = new Search(_room);
        _best = null;
        Ideas();
    }

    [RelayCommand]
    private void DoIt()
    {
        if (_best is not { } b) return;
        _picked = _pickedDoor = -1;
        Change(b.Room);
    }

    private void Ideas()
    {
        foreach (var n in new[] { nameof(CanSearch), nameof(SearchWord), nameof(BestWord), nameof(BestNumbers), nameof(HasBest), nameof(IdeaReady), nameof(NextBest), nameof(HasNextBest) }) OnPropertyChanged(n);
    }

    private void Numbers()
    {
        foreach (var n in new[] { nameof(Seconds), nameof(SecondsWords), nameof(Versus), nameof(Sooner), nameof(HasBefore), nameof(Detail) }) OnPropertyChanged(n);
    }

    public string Shared { get => _shared; set => SetProperty(ref _shared, value); }

    private void Everything()
    {
        OnPropertyChanged(string.Empty);
        Drawn?.Invoke();
    }
}
