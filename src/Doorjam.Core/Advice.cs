using System.Collections.Immutable;

namespace Doorjam.Core;

/// <summary>One change to the room and what it does to the time.</summary>
public sealed record Change(string Text, Layout Room, float Seconds, float Saves);

/// <summary>
/// Tries one change at a time (each table a step each way, each door wider, each locked door open, everyone told
/// about the other door). Everything runs once; whatever looks promising runs again until it has the full
/// number of runs, so a lucky crowd does not win.
/// </summary>
public sealed class Search
{
    public const int Runs = 3, Finalists = 8;
    public const float Clear = 1.5f; // smaller savings than this come and go with the crowd
    private readonly List<(string Text, Layout Room)> _ideas = [];
    private readonly float[] _sum, _firsts;
    private readonly int[] _runs;
    private List<int> _finals = [];
    private readonly Layout _from;
    private int _next;
    private Crowd? _crowd;

    public Search(Layout start)
    {
        _from = start;
        _ideas.Add(("", start));
        for (var i = 0; i < start.Doors.Length; i++)
        {
            var d = start.Doors[i];
            if (!d.Open) _ideas.Add(("Unlock the closed door", start with { Doors = start.Doors.SetItem(i, d with { Open = true }) }));
        }

        if (start.Know < .95 && start.Doors.Count(d => d.Open) > 1) _ideas.Add(("Tell everyone about the other door", start with { Know = 1 }));

        for (var i = 0; i < start.Things.Length; i++)
        {
            var t = start.Things[i];
            if (t.Kind is Kind.Pillar or Kind.Wall) continue; // nobody is moving a pillar before Saturday
            foreach (var step in new[] { .5, 1.0 })
                foreach (var (dx, dy, way) in new[] { (-1, 0, "left"), (1, 0, "right"), (0, -1, "up"), (0, 1, "down") })
                {
                    var moved = t with { X = t.X + dx * step, Y = t.Y + dy * step };
                    if (!Allowed(start, i, moved)) continue;
                    _ideas.Add(($"Move this table {(step == 1 ? "1 m" : "50 cm")} {way}", start with { Things = start.Things.SetItem(i, moved) }));
                }

            var turned = t.Turned();
            if (!t.IsRound && Math.Abs(t.W - t.H) > .3 && Allowed(start, i, turned)) _ideas.Add(("Turn this table", start with { Things = start.Things.SetItem(i, turned) }));
        }

        (_sum, _firsts, _runs) = (new float[_ideas.Count], new float[_ideas.Count], new int[_ideas.Count]);
    }

    public int Total => _ideas.Count - 1;
    public int Tried => Math.Min(_next, Total);
    public bool Checking => _next >= _ideas.Count && !Done;
    public bool Done { get; private set; }
    private int Now => _next < _ideas.Count ? _next : _finals.Count > 0 ? _finals[0] : 0;
    public Layout Trying => _ideas[Now].Room;
    public string TryingWords => Now == 0 ? "the room as it is" : _ideas[Now].Text.ToLowerInvariant();
    public float Base => _runs[0] < Runs ? -1 : _sum[0] / Runs;
    public Change? Best => Ranked.FirstOrDefault();
    public IEnumerable<Change> Ranked => _runs[0] < Runs ? [] : Enumerable.Range(1, _ideas.Count - 1).Where(i => _runs[i] == Runs)
        .Select(i => new Change(_ideas[i].Text, _ideas[i].Room, _sum[i] / Runs, Base - _sum[i] / Runs)).Where(c => c.Saves >= Clear).OrderByDescending(c => c.Saves);

    /// <summary>Works for about this many milliseconds, then hands back.</summary>
    public void Work(double ms)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!Done && clock.Elapsed.TotalMilliseconds < ms)
        {
            var i = Now;
            _crowd ??= new Crowd(_ideas[i].Room, _runs[i] + 1, record: false);
            for (var k = 0; k < 8 && !_crowd.Done; k++) _crowd.Step();
            // No point finishing a first run that is already clearly slower than the same crowd in the room as it is.
            var hopeless = _next < _ideas.Count && i > 0 && _crowd.Time > _firsts[0] + .5f;
            if (!_crowd.Done && !hopeless) continue;
            var took = hopeless || _crowd.Trapped > 0 ? 900 : _crowd.LastOut;
            _crowd = null;
            if (_runs[i]++ == 0) _firsts[i] = took;
            _sum[i] += took;
            if (_next < _ideas.Count)
            {
                // The room as it is always gets its full number of runs before anything is compared with it.
                if (i > 0 || _runs[0] == Runs) _next++;
                if (_next == _ideas.Count) _finals = [.. Enumerable.Range(1, _ideas.Count - 1).Where(n => _firsts[n] < 900).OrderBy(n => _firsts[n]).Take(Finalists)];
            }
            else if (_runs[i] == Runs) _finals.RemoveAt(0);
            Done = _next == _ideas.Count && _finals.Count == 0;
        }
    }

    /// <summary>A table may not end up on another table, through a wall or across a doorway.</summary>
    public static bool Allowed(Layout room, int index, Thing t)
    {
        double hw = t.W / 2, hh = t.H / 2;
        if (t.X - hw < -.01 || t.Y - hh < -.01 || t.X + hw > room.W + .01 || t.Y + hh > room.H + .01) return false;
        for (var i = 0; i < room.Things.Length; i++)
        {
            if (i == index) continue;
            var o = room.Things[i];
            if (Math.Abs(o.X - t.X) < (o.W + t.W) / 2 + .05 && Math.Abs(o.Y - t.Y) < (o.H + t.H) / 2 + .05) return false;
        }

        return room.Doors.All(d => { var (x, y) = room.DoorMiddle(d); return t.Distance(x, y, out _, out _) > .6; });
    }
}
