namespace Doorjam.Core;

/// <summary>
/// Walking distance to one door from everywhere in the room, found by fast marching:
/// a wave starts in the doorway and spreads around the furniture. People walk down its slope.
/// </summary>
public sealed class Field
{
    public const double Cell = .15, Margin = .9;
    private readonly int _nx, _ny;
    private readonly float[] _t;
    private readonly bool[] _blocked;

    private Field(int nx, int ny, bool[] blocked)
    {
        _nx = nx;
        _ny = ny;
        _blocked = blocked;
        _t = new float[nx * ny];
        Array.Fill(_t, float.PositiveInfinity);
    }

    public static Field To(Layout room, Door door, double clearance)
    {
        int nx = (int)Math.Ceiling((room.W + 2 * Margin) / Cell) + 1, ny = (int)Math.Ceiling((room.H + 2 * Margin) / Cell) + 1;
        var blocked = new bool[nx * ny];
        for (var j = 0; j < ny; j++)
        for (var i = 0; i < nx; i++)
        {
            double x = i * Cell - Margin, y = j * Cell - Margin;
            var inside = x >= clearance && y >= clearance && x <= room.W - clearance && y <= room.H - clearance;
            if (!inside && !InDoorway(room, door, x, y, Math.Min(clearance, door.Width / 2 - Cell * .55))) { blocked[j * nx + i] = true; continue; }
            foreach (var t in room.Things)
                if (t.Distance(x, y, out _, out _) < clearance - .02) { blocked[j * nx + i] = true; break; }
        }

        var f = new Field(nx, ny, blocked);
        var (mx, my) = room.DoorMiddle(door);
        var (ox, oy) = Layout.Outward(door.Side);
        f.March(mx + ox * .55, my + oy * .55, door.Width / 2, ox != 0);
        return f;
    }

    private static bool InDoorway(Layout room, Door d, double x, double y, double gap)
    {
        var (mx, my) = room.DoorMiddle(d);
        var (ox, oy) = Layout.Outward(d.Side);
        double along = ox != 0 ? y - my : x - mx, off = (x - mx) * ox + (y - my) * oy;
        return Math.Abs(along) <= d.Width / 2 - gap && off > -.45 && off < Margin;
    }

    private void March(double sx, double sy, double half, bool vertical)
    {
        var queue = new PriorityQueue<int, float>();
        for (var j = 0; j < _ny; j++)
        for (var i = 0; i < _nx; i++)
        {
            double x = i * Cell - Margin - sx, y = j * Cell - Margin - sy;
            if (_blocked[j * _nx + i] || Math.Abs(vertical ? x : y) > Cell * .55 || Math.Abs(vertical ? y : x) > half) continue;
            _t[j * _nx + i] = 0;
            queue.Enqueue(j * _nx + i, 0);
        }

        var done = new bool[_t.Length];
        while (queue.TryDequeue(out var c, out _))
        {
            if (done[c]) continue;
            done[c] = true;
            int i = c % _nx, j = c / _nx;
            if (i > 0) Reach(c - 1);
            if (i < _nx - 1) Reach(c + 1);
            if (j > 0) Reach(c - _nx);
            if (j < _ny - 1) Reach(c + _nx);
        }

        void Reach(int c)
        {
            if (done[c] || _blocked[c]) return;
            int i = c % _nx, j = c / _nx;
            var a = Math.Min(i > 0 ? _t[c - 1] : float.PositiveInfinity, i < _nx - 1 ? _t[c + 1] : float.PositiveInfinity);
            var b = Math.Min(j > 0 ? _t[c - _nx] : float.PositiveInfinity, j < _ny - 1 ? _t[c + _nx] : float.PositiveInfinity);
            if (a > b) (a, b) = (b, a);
            const float h = (float)Cell;
            var v = b - a >= h ? a + h : (a + b + MathF.Sqrt(2 * h * h - (a - b) * (a - b))) / 2;
            if (v >= _t[c]) return;
            _t[c] = v;
            queue.Enqueue(c, v);
        }
    }

    private int At(double x, double y)
    {
        var i = Math.Clamp((int)Math.Round((x + Margin) / Cell), 0, _nx - 1);
        var j = Math.Clamp((int)Math.Round((y + Margin) / Cell), 0, _ny - 1);
        return j * _nx + i;
    }

    /// <summary>Metres still to walk. Infinite when there is no way through.</summary>
    public float Distance(double x, double y)
    {
        var c = At(x, y);
        if (!float.IsInfinity(_t[c])) return _t[c];
        var best = float.PositiveInfinity;
        int i0 = c % _nx, j0 = c / _nx;
        for (var j = Math.Max(0, j0 - 2); j <= Math.Min(_ny - 1, j0 + 2); j++)
        for (var i = Math.Max(0, i0 - 2); i <= Math.Min(_nx - 1, i0 + 2); i++)
            best = Math.Min(best, _t[j * _nx + i] + (float)Cell * (Math.Abs(i - i0) + Math.Abs(j - j0)));
        return best;
    }

    /// <summary>The way downhill, blended over the cells around the point.</summary>
    public (float X, float Y) Way(double x, double y)
    {
        var c0 = At(x, y);
        int i0 = c0 % _nx, j0 = c0 / _nx;
        float gx = 0, gy = 0;
        for (var j = Math.Max(1, j0 - 1); j <= Math.Min(_ny - 2, j0 + 1); j++)
        for (var i = Math.Max(1, i0 - 1); i <= Math.Min(_nx - 2, i0 + 1); i++)
        {
            var c = j * _nx + i;
            if (float.IsInfinity(_t[c])) continue;
            var dx = Slope(_t[c - 1], _t[c], _t[c + 1]);
            var dy = Slope(_t[c - _nx], _t[c], _t[c + _nx]);
            var k = i == i0 && j == j0 ? 2f : 1f;
            gx -= dx * k;
            gy -= dy * k;
        }

        var n = MathF.Sqrt(gx * gx + gy * gy);
        if (n > 1e-4f) return (gx / n, gy / n);

        // Off the map (squeezed against a table): head for the best cell nearby.
        var best = float.PositiveInfinity;
        int bi = i0, bj = j0;
        for (var j = Math.Max(0, j0 - 3); j <= Math.Min(_ny - 1, j0 + 3); j++)
        for (var i = Math.Max(0, i0 - 3); i <= Math.Min(_nx - 1, i0 + 3); i++)
            if (_t[j * _nx + i] < best) (best, bi, bj) = (_t[j * _nx + i], i, j);
        float ex = bi - i0, ey = bj - j0;
        n = MathF.Sqrt(ex * ex + ey * ey);
        return n < .5f ? (0, 0) : (ex / n, ey / n);

        static float Slope(float a, float m, float b)
        {
            bool l = !float.IsInfinity(a), r = !float.IsInfinity(b);
            return l && r ? (b - a) / 2 : r ? Math.Min(b - m, 0) : l ? Math.Max(m - a, 0) : 0;
        }
    }
}
