namespace Doorjam.Core;

/// <summary>
/// People leaving a room. Each one heads for a door and keeps a gap to whoever is in front, after the
/// "collision-free speed model" of Tordeux, Chraibi and Seyfried (2016): speed = gap / time headway, up to a walking pace.
/// </summary>
public sealed class Crowd
{
    public const float Dt = .05f, Radius = .2f, FrameEvery = .1f;
    /// <summary>Seconds kept behind the person in front, and the room a body needs. Set so that doors pass a realistic number of people (see the tests).</summary>
    private const float Headway = 1.2f, Size = .5f, Near = 1.7f, Push = 8, PushRange = .1f;
    private readonly Layout _room;
    private readonly Field?[] _fields;
    private readonly float _dt;
    private readonly Random _rnd;
    private readonly float[] _x, _y, _ex, _ey, _pace, _start, _late, _leftAt, _v, _still, _todo;
    private readonly int[] _door, _out;
    private readonly bool[] _knows;
    private float _nextChoice, _nextFrame, _lastMove;
    private int _in, _steps;
    private readonly int[] _near, _nearCount;

    public Crowd(Layout room, int seed = 1, float dt = Dt, bool record = true, Field?[]? fields = null)
    {
        _room = room;
        _dt = dt;
        _rnd = new Random(7919 * seed + 17);
        _fields = fields ?? Fields(room);
        var seats = Seats(room, new Random(4753));  // the same seats every time, so two layouts can be compared
        Count = _in = seats.Count;
        _x = seats.Select(s => (float)s.X).ToArray();
        _y = seats.Select(s => (float)s.Y).ToArray();
        _ex = new float[Count];
        _ey = new float[Count];
        _v = new float[Count];
        _near = new int[Count * Count];
        _nearCount = new int[Count];
        _still = new float[Count];
        _todo = new float[Count];
        _late = new float[Count];
        _leftAt = new float[Count];
        _door = new int[Count];
        _knows = new bool[Count];
        _pace = new float[Count];
        _start = new float[Count];
        var who = new Random(271);
        for (var i = 0; i < Count; i++)
        {
            _knows[i] = (i * 0.61803398875 + .31) % 1 < room.Know;
            _pace[i] = (float)Math.Clamp(1.3 + .2 * Gauss(who), .8, 1.8);
            _start[i] = (float)(who.NextDouble() * 2.5);
            _leftAt[i] = float.PositiveInfinity;
            _door[i] = -1;
        }

        _out = new int[room.Doors.Length];
        Cols = (int)Math.Ceiling(room.W / HeatCell);
        Rows = (int)Math.Ceiling(room.H / HeatCell);
        Heat = new float[Cols * Rows];
        Record = record;
        Choose();
        if (record) Keep();
    }

    public const double HeatCell = .25;

    public int Count { get; }
    public int Cols { get; }
    public int Rows { get; }

    /// <summary>Seconds lost to queueing, by place.</summary>
    public float[] Heat { get; }
    public bool Record { get; }
    public float Time { get; private set; }
    public int Inside => _in;
    public bool Done { get; private set; }

    /// <summary>People who never found a way out, because something blocks it.</summary>
    public int Trapped { get; private set; }

    /// <summary>When the last person got out.</summary>
    public float LastOut { get; private set; }
    public IReadOnlyList<int> OutBy => _out;
    public IReadOnlyList<float> Late => _late;
    public IReadOnlyList<float> LeftAt => _leftAt;
    public int LeftBy(int person) => _door[person];

    /// <summary>One entry per tenth of a second: x, y, heading x, heading y, seconds lost, for everybody.</summary>
    public List<float[]> Frames { get; } = [];
    public List<int> InsideAt { get; } = [];

    public static Field?[] Fields(Layout room) => room.Doors.Select(d => d.Open ? Field.To(room, d, Radius) : null).ToArray();

    public void RunToEnd()
    {
        while (!Done) Step();
    }

    public void Step()
    {
        if (Done) return;
        if (Time >= _nextChoice)
        {
            Choose();
            _nextChoice += .5f;
        }

        if (_steps++ % 4 == 0) Neighbours();

        // Headings first, from where everybody is now; then everybody moves.
        for (var i = 0; i < Count; i++)
        {
            if (_leftAt[i] <= Time || _door[i] < 0 || Time < _start[i]) { _v[i] = 0; continue; }
            var (gx, gy) = _fields[_door[i]]!.Way(_x[i], _y[i]);
            _todo[i] = _fields[_door[i]]!.Distance(_x[i], _y[i]);
            float px = 0, py = 0;
            for (var q = 0; q < _nearCount[i]; q++)
            {
                var j = _near[i * Count + q];
                if (_leftAt[j] <= Time) continue;
                float dx = _x[i] - _x[j], dy = _y[i] - _y[j];
                if (dx > .9f || dx < -.9f || dy > .9f || dy < -.9f) continue;
                var s = MathF.Max(MathF.Sqrt(dx * dx + dy * dy), .01f);
                var k = Push * MathF.Exp((Size - s) / PushRange) / s;
                px += dx * k;
                py += dy * k;
            }

            // Someone standing behind you never makes you turn round: only their sideways push counts.
            var back = px * gx + py * gy;
            if (back > 0) { px -= back * gx; py -= back * gy; }
            var p = MathF.Sqrt(px * px + py * py);
            if (p > 1.2f) { px *= 1.2f / p; py *= 1.2f / p; }
            float ex = gx + px, ey = gy + py, n = MathF.Sqrt(ex * ex + ey * ey);
            if (n < .05f) { ex = gx; ey = gy; n = 1; }
            ex /= n;
            ey /= n;
            if (_v[i] < .08f)
            {
                // Shuffling from foot to foot is how a stuck knot of people comes loose.
                var a = (float)(_rnd.NextDouble() - .5) * 1.4f;
                (ex, ey) = (ex * MathF.Cos(a) - ey * MathF.Sin(a), ex * MathF.Sin(a) + ey * MathF.Cos(a));
            }

            // Turning takes a moment.
            var turn = _ex[i] == 0 && _ey[i] == 0 ? 1 : MathF.Min(1, _dt / .15f);
            ex = _ex[i] + (ex - _ex[i]) * turn;
            ey = _ey[i] + (ey - _ey[i]) * turn;
            n = MathF.Max(MathF.Sqrt(ex * ex + ey * ey), .001f);
            _ex[i] = ex / n;
            _ey[i] = ey / n;
        }

        for (var i = 0; i < Count; i++)
        {
            if (_leftAt[i] <= Time || _door[i] < 0 || Time < _start[i]) continue;
            var gap = float.PositiveInfinity;
            for (var q = 0; q < _nearCount[i]; q++)
            {
                var j = _near[i * Count + q];
                if (_leftAt[j] <= Time) continue;
                float dx = _x[j] - _x[i], dy = _y[j] - _y[i];
                if (dx > Near || dx < -Near || dy > Near || dy < -Near) continue;
                var ahead = dx * _ex[i] + dy * _ey[i];
                if (ahead <= 0 || MathF.Abs(dx * _ey[i] - dy * _ex[i]) > Size * .9f) continue;
                // After a second of "after you", whoever is nearer the door goes.
                if (_still[i] > 1 && (_door[i] == _door[j] ? _todo[i] < _todo[j] : i < j)) continue;
                gap = MathF.Min(gap, MathF.Sqrt(dx * dx + dy * dy) - Size);
            }

            _v[i] = MathF.Min(_still[i] > 1 ? .4f : _pace[i], MathF.Max(0, gap / Headway));
            _still[i] = _v[i] < .03f ? _still[i] + _dt : _v[i] > .15f && _still[i] <= 1 || _still[i] > 1.6f ? 0 : _still[i] + (_still[i] > 1 ? _dt : 0);
        }

        Time += _dt;
        var moved = false;
        for (var i = 0; i < Count; i++)
        {
            if (_leftAt[i] < Time || _door[i] < 0 || Time < _start[i]) continue;
            float ox = _x[i], oy = _y[i];
            _x[i] += _ex[i] * _v[i] * _dt;
            _y[i] += _ey[i] * _v[i] * _dt;
            KeepClear(i);
            moved |= MathF.Abs(_x[i] - ox) + MathF.Abs(_y[i] - oy) > .002f;
            if (_v[i] < _pace[i] * .35f)
            {
                _late[i] += _dt;
                int c = (int)(_x[i] / HeatCell), r = (int)(_y[i] / HeatCell);
                if (c >= 0 && r >= 0 && c < Cols && r < Rows) Heat[r * Cols + c] += _dt;
            }

            var d = _room.Doors[_door[i]];
            var (mx, my) = _room.DoorMiddle(d);
            var (wx, wy) = Layout.Outward(d.Side);
            if ((_x[i] - mx) * wx + (_y[i] - my) * wy > .3)
            {
                _leftAt[i] = LastOut = Time;
                _out[_door[i]]++;
                _in--;
            }
        }

        if (moved) _lastMove = Time;
        if (Record && Time >= _nextFrame - 1e-4f) Keep();
        if (_in == 0 || Time - _lastMove > 15 || Time > 900)
        {
            Trapped = _in;
            Done = true;
            if (Record) Keep();
        }
    }

    /// <summary>Who could matter to whom for the next four steps, so nobody has to look at the whole room.</summary>
    private void Neighbours()
    {
        const float reach = Near + .9f;
        Array.Clear(_nearCount);
        for (var i = 0; i < Count; i++)
        {
            if (_leftAt[i] <= Time) continue;
            for (var j = i + 1; j < Count; j++)
            {
                if (_leftAt[j] <= Time || MathF.Abs(_x[i] - _x[j]) > reach || MathF.Abs(_y[i] - _y[j]) > reach) continue;
                _near[i * Count + _nearCount[i]++] = j;
                _near[j * Count + _nearCount[j]++] = i;
            }
        }
    }

    private void Keep()
    {
        var f = new float[Count * 5];
        for (var i = 0; i < Count; i++)
        {
            f[i * 5] = _leftAt[i] <= Time ? float.NaN : _x[i];
            f[i * 5 + 1] = _y[i];
            f[i * 5 + 2] = _ex[i];
            f[i * 5 + 3] = _ey[i];
            f[i * 5 + 4] = _late[i];
        }

        Frames.Add(f);
        InsideAt.Add(_in);
        _nextFrame += FrameEvery;
    }

    /// <summary>Everyone who knows the other doors picks the one that looks quickest, counting the people ahead of them.</summary>
    private void Choose()
    {
        var n = _room.Doors.Length;
        var far = new float[Count * n];
        for (var d = 0; d < n; d++)
        for (var i = 0; i < Count; i++)
            far[i * n + d] = _leftAt[i] <= Time ? float.PositiveInfinity : _fields[d]?.Distance(_x[i], _y[i]) ?? float.PositiveInfinity;
        var before = (int[])_door.Clone();
        for (var i = 0; i < Count; i++)
        {
            if (_leftAt[i] <= Time) continue;
            var best = float.PositiveInfinity;
            var pick = -1;
            for (var d = 0; d < n; d++)
            {
                var f = far[i * n + d];
                if (float.IsInfinity(f)) continue;
                if (!_knows[i] && d != 0 && !float.IsInfinity(far[i * n])) continue; // back the way they came
                var ahead = 0;
                for (var j = 0; j < Count; j++) if (j != i && before[j] == d && far[j * n + d] < f) ahead++;
                var wait = MathF.Max(f / 1.3f, ahead / (1.3f * (float)_room.Doors[d].Width));
                if (before[i] == d) wait -= 1.5f; // changing your mind costs something
                if (wait < best) (best, pick) = (wait, d);
            }

            _door[i] = pick;
        }
    }

    private void KeepClear(int i)
    {
        double x = _x[i], y = _y[i];
        foreach (var t in _room.Things)
        {
            var d = t.Distance(x, y, out var nx, out var ny);
            if (d >= Radius) continue;
            double dx = x - nx, dy = y - ny, l = Math.Sqrt(dx * dx + dy * dy);
            if (l < 1e-5) continue;
            var k = (d < 0 ? -1 : 1) * Radius / l;
            x = nx + dx * k;
            y = ny + dy * k;
        }

        // Outside walls, except in the doorway being used.
        var door = _room.Doors[_door[i]];
        var (mx, my) = _room.DoorMiddle(door);
        bool vertical = door.Side is Side.Left or Side.Right;
        var along = vertical ? y - my : x - mx;
        var free = Math.Max(.02, door.Width / 2 - Radius);
        var inGap = Math.Abs(along) < door.Width / 2;
        if (!(inGap && door.Side == Side.Left) && x < Radius) x = Radius;
        if (!(inGap && door.Side == Side.Right) && x > _room.W - Radius) x = _room.W - Radius;
        if (!(inGap && door.Side == Side.Top) && y < Radius) y = Radius;
        if (!(inGap && door.Side == Side.Bottom) && y > _room.H - Radius) y = _room.H - Radius;
        if (inGap)
        {
            var (ox, oy) = Layout.Outward(door.Side);
            var off = (x - mx) * ox + (y - my) * oy;
            if (off > -.02)
            {
                if (vertical) y = my + Math.Clamp(along, -free, free);
                else x = mx + Math.Clamp(along, -free, free);
            }
        }

        _x[i] = (float)x;
        _y[i] = (float)y;
    }

    /// <summary>People start on chairs around the tables, then wherever there is floor.</summary>
    public static List<(double X, double Y)> Seats(Layout room, Random rnd)
    {
        var list = new List<(double X, double Y)>();
        var rings = room.Things.Where(t => t.Kind is Kind.Table or Kind.Round).Select(Chairs).ToList();
        var most = rings.Count == 0 ? 0 : rings.Max(r => r.Count);
        for (var k = 0; k < most; k++)
            foreach (var r in rings)
                if (k < r.Count && list.Count < room.People && Free(r[k].X, r[k].Y, .45)) list.Add(r[k]);
        for (var (tries, gap) = (0, .75); list.Count < room.People && tries < 9000; tries++)
        {
            if (tries % 1500 == 1499) gap -= .06;
            double x = .4 + rnd.NextDouble() * (room.W - .8), y = .4 + rnd.NextDouble() * (room.H - .8);
            if (Free(x, y, gap)) list.Add((x, y));
        }

        return list;

        bool Free(double x, double y, double gap) =>
            x > .25 && y > .25 && x < room.W - .25 && y < room.H - .25
            && room.Things.All(t => t.Distance(x, y, out _, out _) > .22)
            && list.All(p => (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) > gap * gap);
    }

    /// <summary>Chair positions around a table, spread evenly and dealt out from opposite sides.</summary>
    public static List<(double X, double Y)> Chairs(Thing t)
    {
        var all = new List<(double X, double Y)>();
        if (t.IsRound)
        {
            var n = Math.Max(3, (int)(Math.PI * (t.W + .5) / .62));
            for (var i = 0; i < n; i++) all.Add((t.X + Math.Cos(i * Math.Tau / n) * (t.W / 2 + .28), t.Y + Math.Sin(i * Math.Tau / n) * (t.W / 2 + .28)));
        }
        else
        {
            var flat = t.W >= t.H;
            var (l, s) = flat ? (t.W, t.H) : (t.H, t.W);
            var n = Math.Max(1, (int)(l / .62));
            foreach (var side in new[] { 1, -1 })
                for (var i = 0; i < n; i++)
                {
                    double a = (i + .5) * l / n - l / 2, b = side * (s / 2 + .28);
                    all.Add(flat ? (t.X + a, t.Y + b) : (t.X + b, t.Y + a));
                }
        }

        return all.Select((p, i) => (p, k: i * 7 % Math.Max(1, all.Count) * 1000 + i)).OrderBy(q => q.k).Select(q => q.p).ToList();
    }

    private static double Gauss(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(Math.Tau * r.NextDouble());
}
