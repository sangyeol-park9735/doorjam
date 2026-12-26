using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Doorjam.Core;

public enum Kind { Table, Round, Pillar, Wall }

public enum Side { Top, Right, Bottom, Left }

/// <summary>Something people walk around. X and Y are the middle, in metres from the top left corner.</summary>
public sealed record Thing(Kind Kind, double X, double Y, double W, double H)
{
    public bool IsRound => Kind is Kind.Round or Kind.Pillar;

    /// <summary>How far a point is from the edge; negative inside. Also gives the nearest point on the edge.</summary>
    public double Distance(double px, double py, out double nx, out double ny)
    {
        double dx = px - X, dy = py - Y;
        if (IsRound)
        {
            var d = Math.Sqrt(dx * dx + dy * dy);
            if (d < 1e-6) { dx = 1; dy = 0; d = 1e-6; nx = X + W / 2; ny = Y; return -W / 2; }
            nx = X + dx / d * W / 2;
            ny = Y + dy / d * W / 2;
            return d - W / 2;
        }

        double hw = W / 2, hh = H / 2, cx = Math.Clamp(dx, -hw, hw), cy = Math.Clamp(dy, -hh, hh);
        if (cx != dx || cy != dy)
        {
            nx = X + cx;
            ny = Y + cy;
            return Math.Sqrt((dx - cx) * (dx - cx) + (dy - cy) * (dy - cy));
        }

        double ox = hw - Math.Abs(dx), oy = hh - Math.Abs(dy);
        if (ox < oy) { nx = X + (dx < 0 ? -hw : hw); ny = py; return -ox; }
        nx = px;
        ny = Y + (dy < 0 ? -hh : hh);
        return -oy;
    }

    public Thing Turned() => this with { W = H, H = W };
}

/// <summary>An opening in an outside wall. At is the middle, measured from the left or the top.</summary>
public sealed record Door(Side Side, double At, double Width, bool Open = true);

/// <summary>A room full of people. The first door is the one they came in by.</summary>
public sealed record Layout(double W, double H, int People, double Know, ImmutableArray<Thing> Things, ImmutableArray<Door> Doors)
{
    public const double MinDoor = .7, MaxDoor = 3;

    public (double X, double Y) DoorMiddle(Door d) => d.Side switch
    {
        Side.Top => (d.At, 0),
        Side.Bottom => (d.At, H),
        Side.Left => (0, d.At),
        _ => (W, d.At),
    };

    public static (double X, double Y) Outward(Side s) => s switch { Side.Top => (0, -1), Side.Bottom => (0, 1), Side.Left => (-1, 0), _ => (1, 0) };

    public double SideLength(Side s) => s is Side.Top or Side.Bottom ? W : H;

    public Layout Fit()
    {
        var things = Things.Select(t => t with
        {
            X = Math.Clamp(t.X, Math.Min(t.W / 2, W / 2), Math.Max(W - t.W / 2, W / 2)),
            Y = Math.Clamp(t.Y, Math.Min(t.H / 2, H / 2), Math.Max(H - t.H / 2, H / 2)),
        }).ToImmutableArray();
        var doors = Doors.Select(d => { var w = Math.Clamp(d.Width, MinDoor, MaxDoor); var l = SideLength(d.Side); return d with { Width = w, At = Math.Clamp(d.At, w / 2 + .1, l - w / 2 - .1) }; }).ToImmutableArray();
        return this with { Things = things, Doors = doors };
    }

    private static string N(double v) => Math.Round(v * 100).ToString(CultureInfo.InvariantCulture);

    /// <summary>The whole room as a short piece of text, for links.</summary>
    public string Encode()
    {
        var b = new StringBuilder($"DJ1_{N(W)}_{N(H)}_{People}_{N(Know)}");
        foreach (var d in Doors) b.Append($"~d{(int)d.Side}_{N(d.At)}_{N(d.Width)}_{(d.Open ? 1 : 0)}");
        foreach (var t in Things) b.Append($"~t{(int)t.Kind}_{N(t.X)}_{N(t.Y)}_{N(t.W)}_{N(t.H)}");
        return b.ToString();
    }

    public static Layout? Decode(string? text)
    {
        if (text is null) return null;
        var at = text.IndexOf("DJ1_", StringComparison.Ordinal);
        if (at < 0) return null;
        try
        {
            var parts = text[(at + 4)..].Trim().Split('~');
            var head = Read(parts[0]);
            var doors = ImmutableArray.CreateBuilder<Door>();
            var things = ImmutableArray.CreateBuilder<Thing>();
            foreach (var p in parts.Skip(1).Take(120))
            {
                var v = Read(p[1..]);
                if (p[0] == 'd' && v[0] is >= 0 and <= 3) doors.Add(new((Side)(int)v[0], v[1] / 100, v[2] / 100, v[3] != 0));
                if (p[0] == 't' && v[0] is >= 0 and <= 3) things.Add(new((Kind)(int)v[0], v[1] / 100, v[2] / 100, Math.Clamp(v[3] / 100, .1, 30), Math.Clamp(v[4] / 100, .1, 30)));
            }
            if (doors.Count == 0) return null;
            return new Layout(Math.Clamp(head[0] / 100, 4, 30), Math.Clamp(head[1] / 100, 4, 24), (int)Math.Clamp(head[2], 1, 250), Math.Clamp(head[3] / 100, 0, 1), things.ToImmutable(), doors.ToImmutable()).Fit();
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or OverflowException or ArgumentException) { return null; }

        static double[] Read(string s) => s.Split('_').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
    }

    // Rooms to start from.
    public static readonly (string Name, Func<Layout> Make)[] Rooms =
    [
        ("Dinner", Dinner), ("Classroom", Classroom), ("Gig", Gig), ("Workshop", Workshop),
    ];

    public static Layout Dinner()
    {
        var t = ImmutableArray.CreateBuilder<Thing>();
        foreach (var (x, y) in new[] { (2.4, 2.3), (5.6, 2.3), (8.8, 2.3), (2.4, 5.6), (5.6, 5.6), (8.8, 5.6) }) t.Add(new(Kind.Round, x, y, 1.6, 1.6));
        t.Add(new(Kind.Table, 11.55, 7.0, .6, 2.4)); // the coat rail, in the way
        t.Add(new(Kind.Table, 6.0, 8.45, 3.4, .7)); // buffet
        return new(13, 9, 64, .2, t.ToImmutable(), [new(Side.Right, 7.2, .9), new(Side.Left, 7.6, .9)]);
    }

    public static Layout Classroom()
    {
        var t = ImmutableArray.CreateBuilder<Thing>();
        for (var r = 0; r < 4; r++) for (var c = 0; c < 3; c++) t.Add(new(Kind.Table, 2.0 + c * 2.7, 2.9 + r * 1.35, 1.8, .5));
        t.Add(new(Kind.Table, 4.6, 1.0, 1.6, .7));
        return new(9.4, 8, 30, 1, t.ToImmutable(), [new(Side.Right, 1.2, .9)]);
    }

    public static Layout Gig()
    {
        ImmutableArray<Thing> t = [new(Kind.Table, 7.5, .8, 7, 1.6), new(Kind.Table, 13.6, 5.2, 1.0, 4.4), new(Kind.Pillar, 4.6, 5.4, .5, .5), new(Kind.Pillar, 10.0, 5.4, .5, .5), new(Kind.Wall, 5.0, 9.4, .15, 1.6)];
        return new(15, 11, 150, .35, t, [new(Side.Bottom, 3.6, 1.4), new(Side.Right, 9.4, 1.2), new(Side.Left, 1.6, .9)]);
    }

    public static Layout Workshop()
    {
        ImmutableArray<Thing> t = [new(Kind.Table, 3.2, 2.6, 3.4, 1.2), new(Kind.Table, 3.2, 5.4, 3.4, 1.2), new(Kind.Table, 8.8, 2.6, 3.4, 1.2), new(Kind.Table, 8.8, 5.4, 3.4, 1.2), new(Kind.Wall, 6.0, 1.5, .15, 3), new(Kind.Table, 7.1, 7.7, 2.2, .8)];
        return new(12, 8.4, 36, .5, t, [new(Side.Bottom, 5.0, 1.0), new(Side.Top, 10.6, .9, false)]);
    }
}
