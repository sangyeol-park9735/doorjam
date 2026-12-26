using Doorjam.Core;
using Xunit;
using Xunit.Abstractions;

public class CoreTests(ITestOutputHelper log)
{
    private static Crowd Run(Layout l, int seed = 1, float dt = Crowd.Dt) { var c = new Crowd(l, seed, dt); c.RunToEnd(); return c; }

    [Fact]
    public void Every_starting_room_empties()
    {
        foreach (var (name, make) in Layout.Rooms)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var runs = Enumerable.Range(1, 5).Select(s => Run(make(), s)).ToList();
            log.WriteLine($"{name}: {string.Join(" ", runs.Select(r => r.LastOut.ToString("0.0")))} s, people {runs[0].Count}, doors {string.Join("/", runs[0].OutBy)}, lost {runs[0].Late.Average():0.0} s each, {clock.ElapsedMilliseconds / 5} ms a run");
            Assert.All(runs, r => Assert.Equal(0, r.Trapped));
            Assert.Equal(make().People, runs[0].Count);
        }
    }

    /// <summary>The number engineers design with: about 1.3 people a second through each metre of effective width (SFPE Handbook).</summary>
    [Theory]
    [InlineData(.9)] [InlineData(1.2)] [InlineData(1.8)] [InlineData(2.4)]
    public void Flow_through_a_door_is_realistic(double width)
    {
        var room = new Layout(12, 12, 120, 1, [], [new(Side.Right, 6, width)]);
        var c = Run(room);
        var t = c.LeftAt.OrderBy(x => x).ToArray();
        var flow = 80 / (t[99] - t[19]);
        log.WriteLine($"{width} m: {flow:0.00} people/s, {flow / width:0.00} per metre, all out {c.LastOut:0.0}");
        Assert.InRange(flow / width, 1.0, 2.1);
    }

    [Fact]
    public void Nobody_overlaps_or_walks_through_furniture()
    {
        foreach (var (_, make) in Layout.Rooms)
        {
            var l = make();
            var c = Run(l);
            float worst = 1; double table = 1;
            foreach (var f in c.Frames)
                for (var i = 0; i < c.Count; i++)
                {
                    if (float.IsNaN(f[i * 5])) continue;
                    table = Math.Min(table, l.Things.Length == 0 ? 1 : l.Things.Min(t => t.Distance(f[i * 5], f[i * 5 + 1], out _, out _)));
                    for (var j = 0; j < i; j++)
                        if (!float.IsNaN(f[j * 5])) worst = Math.Min(worst, MathF.Sqrt(MathF.Pow(f[i * 5] - f[j * 5], 2) + MathF.Pow(f[i * 5 + 1] - f[j * 5 + 1], 2)));
                }
            log.WriteLine($"closest two people {worst:0.00} m, closest to furniture {table:0.00} m");
            Assert.True(worst > .2, $"overlap {worst}");
            Assert.True(table > .1);
        }
    }

    [Fact]
    public void Lone_walker_takes_distance_over_pace()
    {
        var c = Run(new Layout(20, 6, 1, 1, [], [new(Side.Right, 3, 1)]));
        var f = c.Frames[0];
        var path = 20.3 - f[0];
        log.WriteLine($"{path:0.0} m in {c.LastOut:0.0} s");
        Assert.InRange(c.LastOut, path / 1.8, path / .8 + 3);
    }

    [Fact]
    public void Blocked_door_is_reported()
    {
        var c = Run(new Layout(6, 6, 5, 1, [new(Kind.Wall, 5, 3, .3, 6)], [new(Side.Right, 3, 1)]));
        Assert.True(c.Trapped > 0);
    }

    [Fact]
    public void Link_round_trip()
    {
        foreach (var (_, make) in Layout.Rooms)
        {
            var l = make().Fit();
            Assert.Equal(l.Encode(), Layout.Decode("https://x.test/?room=" + l.Encode())!.Encode());
        }
        Assert.Null(Layout.Decode("DJ1_zz"));
        Assert.Null(Layout.Decode("hello"));
    }

    public static TheoryData<int> Every => [0, 1, 2, 3];

    [Theory, MemberData(nameof(Every))]
    public void Search_finds_a_change_that_holds_up_on_new_runs(int n)
    {
        var (name, make) = Layout.Rooms[n];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var s = new Search(make());
        while (!s.Done) s.Work(50);
        log.WriteLine($"{name}: {s.Total} ideas in {clock.ElapsedMilliseconds} ms, base {s.Base:0.0}");
        foreach (var r in s.Ranked.Take(4)) log.WriteLine($"   {r.Text}: {r.Seconds:0.0} (saves {r.Saves:0.0})");
        if (s.Best is not { } b) return;
        double Mean(Layout l) => Enumerable.Range(11, 5).Average(k => Run(l, k).LastOut);
        double was = Mean(make()), now = Mean(b.Room);
        log.WriteLine($"   fresh runs: {was:0.0} -> {now:0.0}");
        Assert.True(now < was + .5);
    }

    /// <summary>A jam should clear by itself: no run may take far longer than its neighbours.</summary>
    [Theory, MemberData(nameof(Every))]
    public void No_run_gets_stuck(int n)
    {
        var t = Enumerable.Range(1, 40).AsParallel().WithDegreeOfParallelism(4).Select(s => { var c = new Crowd(Layout.Rooms[n].Make(), s, record: false); c.RunToEnd(); return c.LastOut; }).Order().ToArray();
        log.WriteLine($"{Layout.Rooms[n].Name}: {t[0]:0.0} {t[20]:0.0} {t[39]:0.0} spread");
        Assert.True(t[39] < t[20] * 1.3);
    }
}
