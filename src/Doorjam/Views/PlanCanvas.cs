using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Input;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;
using Windows.System;

namespace Doorjam.Views;

/// <summary>
/// The room from above. Drag tables and doors; tap one to hold it; the arrow keys nudge it ten centimetres.
/// </summary>
public sealed partial class PlanCanvas : SKCanvasElement
{
    private PlanViewModel? _vm;
    private Panel? _hands;
    private float _scale = 40, _left, _top;
    private int _thing = -1, _door = -1;
    private Point _down;
    private double _offX, _offY;
    private bool _dragging;
    private Layout? _next;

    public PlanCanvas()
    {
        IsTabStop = true;
        KeyDown += OnKey;
        SizeChanged += (_, _) => Invalidate();
    }

    public void Attach(PlanViewModel vm)
    {
        _vm = vm;
        vm.Drawn += Invalidate;
    }

    /// <summary>
    /// A drawing has nothing behind it for hit testing to land on, so the panel around it takes the pointer.
    /// </summary>
    public void ListenOn(Panel hands)
    {
        _hands = hands;
        hands.ManipulationMode = ManipulationModes.None;
        hands.PointerPressed += OnDown;
        hands.PointerMoved += OnMove;
        hands.PointerReleased += OnUp;
        hands.PointerCanceled += OnUp;
        hands.PointerCaptureLost += OnUp;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    /// <summary>Called once a frame, so a fast finger does not start more runs than the screen can show.</summary>
    public void Settle()
    {
        if (_next is not { } n || _vm is null) return;
        _next = null;
        _vm.Change(n);
    }

    // Pointer

    private (double X, double Y) Metres(Point p) => ((p.X - _left) / _scale, (p.Y - _top) / _scale);

    private void OnDown(object sender, PointerRoutedEventArgs e)
    {
        if (_vm is null) return;
        Focus(FocusState.Pointer);
        _hands!.CapturePointer(e.Pointer);
        var p = e.GetCurrentPoint(this).Position;
        var (x, y) = Metres(p);
        var reach = e.Pointer.PointerDeviceType == PointerDeviceType.Touch ? 22 / _scale : 9 / _scale;
        (_thing, _door) = (-1, -1);
        for (var i = 0; i < _vm.Room.Doors.Length; i++)
        {
            var d = _vm.Room.Doors[i];
            var (mx, my) = _vm.Room.DoorMiddle(d);
            bool flat = d.Side is Side.Top or Side.Bottom;
            if (Math.Abs(flat ? x - mx : y - my) < d.Width / 2 + reach && Math.Abs(flat ? y - my : x - mx) < .35 + reach) _door = i;
        }

        if (_door < 0)
        {
            var near = (double)reach;
            for (var i = 0; i < _vm.Room.Things.Length; i++)
            {
                var d = _vm.Room.Things[i].Distance(x, y, out _, out _);
                if (d < near) (near, _thing) = (d, i);
            }
        }

        _down = p;
        _dragging = false;
        if (_thing >= 0) (_offX, _offY) = (_vm.Room.Things[_thing].X - x, _vm.Room.Things[_thing].Y - y);
        if (_vm.Picked != _thing || _vm.PickedDoor != _door) _vm.Pick(_thing, _door);
        e.Handled = true;
    }

    private void OnMove(object sender, PointerRoutedEventArgs e)
    {
        if (_vm is null || (_thing < 0 && _door < 0)) return;
        var p = e.GetCurrentPoint(this).Position;
        if (!_dragging)
        {
            if (Math.Abs(p.X - _down.X) + Math.Abs(p.Y - _down.Y) < 5) return;
            _dragging = true;
            _vm.Hold(true);
        }

        var (x, y) = Metres(p);
        var room = _vm.Room;
        if (_thing >= 0)
        {
            var t = room.Things[_thing];
            _next = room with { Things = room.Things.SetItem(_thing, t with { X = Snap(x + _offX), Y = Snap(y + _offY) }) };
        }
        else
        {
            // A door slides along its wall and turns the corner when the pointer does.
            var side = new[] { (Side.Top, y), (Side.Right, room.W - x), (Side.Bottom, room.H - y), (Side.Left, x) }.MinBy(s => s.Item2).Item1;
            _next = room with { Doors = room.Doors.SetItem(_door, room.Doors[_door] with { Side = side, At = Snap(side is Side.Top or Side.Bottom ? x : y) }) };
        }

        e.Handled = true;
    }

    private static double Snap(double v) => Math.Round(v * 20) / 20;

    private void OnUp(object sender, PointerRoutedEventArgs e)
    {
        if (_vm is null) return;
        (_thing, _door) = (-1, -1);
        if (!_dragging) return;
        _dragging = false;
        Settle();
        _vm.Hold(false);
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (_vm is null) return;
        var step = e.Key switch { VirtualKey.Left => (-.1, 0.0), VirtualKey.Right => (.1, 0), VirtualKey.Up => (0, -.1), VirtualKey.Down => (0, .1), _ => (0, 0) };
        if (step != (0, 0) && _vm.HasThing)
        {
            var t = _vm.Room.Things[_vm.Picked];
            _vm.Change(_vm.Room with { Things = _vm.Room.Things.SetItem(_vm.Picked, t with { X = t.X + step.Item1, Y = t.Y + step.Item2 }) });
        }
        else if (step != (0, 0) && _vm.HasDoor)
        {
            var d = _vm.Room.Doors[_vm.PickedDoor];
            _vm.Change(_vm.Room with { Doors = _vm.Room.Doors.SetItem(_vm.PickedDoor, d with { At = d.At + step.Item1 + step.Item2 }) });
        }
        else if (e.Key == VirtualKey.Space) _vm.PlayCommand.Execute(null);
        else if (e.Key is VirtualKey.Delete or VirtualKey.Back) _vm.RemoveCommand.Execute(null);
        else return;
        e.Handled = true;
    }

    // Drawing, in metres

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        if (_vm is not { } vm) return;
        var room = vm.Room;
        float w = (float)room.W, h = (float)room.H;
        const float air = 1.15f; // room outside for people who are out
        _scale = Math.Min((float)area.Width / (w + 2 * air), (float)area.Height / (h + 2 * air));
        (_left, _top) = (((float)area.Width - w * _scale) / 2, ((float)area.Height - h * _scale) / 2);
        canvas.Save();
        canvas.Translate(_left, _top);
        canvas.Scale(_scale);
        using var p = new SKPaint { IsAntialias = true, Color = Ink.Floor };
        canvas.DrawRect(0, 0, w, h, p);
        p.Color = Ink.Line.WithAlpha(110);
        p.StrokeWidth = .012f;
        for (var x = 1f; x < w; x++) canvas.DrawLine(x, 0, x, h, p);
        for (var y = 1f; y < h; y++) canvas.DrawLine(0, y, w, y, p);

        Heat(canvas, vm.Run);
        var trying = vm.Searching?.Trying;
        for (var i = 0; i < room.Things.Length; i++) Draw(canvas, room, room.Things[i], i == vm.Picked, false);
        if (vm.IdeaReady) trying = vm.Best!.Room;
        if (trying is not null)
            for (var i = 0; i < Math.Min(room.Things.Length, trying.Things.Length); i++)
                if (trying.Things[i] != room.Things[i]) Draw(canvas, room, trying.Things[i], false, true);
        Walls(canvas, vm, w, h, trying);
        People(canvas, vm);
        canvas.Restore();
        Ruler(canvas, area);
    }

    private static SKRect Box(Thing t) => new((float)(t.X - t.W / 2), (float)(t.Y - t.H / 2), (float)(t.X + t.W / 2), (float)(t.Y + t.H / 2));

    private static void Draw(SKCanvas c, Layout room, Thing t, bool held, bool ghost)
    {
        using var p = new SKPaint { IsAntialias = true };
        var box = Box(t);
        void Shape(SKRect r) { if (t.IsRound) c.DrawOval(r, p); else c.DrawRoundRect(r, .06f, .06f, p); }
        if (ghost)
        {
            p.Color = Ink.Teal.WithAlpha(60);
            Shape(box);
            p.Style = SKPaintStyle.Stroke;
            p.StrokeWidth = .05f;
            p.Color = Ink.Teal;
            Shape(box);
            return;
        }

        if (t.Kind is Kind.Table or Kind.Round)
        {
            p.Color = Ink.Line;
            foreach (var (x, y) in Crowd.Chairs(t))
                if (x > .2 && y > .2 && x < room.W - .2 && y < room.H - .2) c.DrawRoundRect(new((float)x - .17f, (float)y - .17f, (float)x + .17f, (float)y + .17f), .07f, .07f, p);
        }

        p.Color = t.Kind switch { Kind.Wall or Kind.Pillar => new SKColor(0x8F, 0xA1, 0xAD), _ => new SKColor(0x3F, 0x56, 0x67) };
        Shape(box);
        if (t.Kind is Kind.Table or Kind.Round)
        {
            box.Inflate(-.07f, -.07f);
            p.Color = new(0x4B, 0x65, 0x77);
            Shape(box);
            box.Inflate(.07f, .07f);
        }

        if (!held) return;
        box.Inflate(.08f, .08f);
        p.Style = SKPaintStyle.Stroke;
        p.StrokeWidth = .05f;
        p.Color = Ink.Teal;
        Shape(box);
    }

    /// <summary>Where the queueing time went, as a warm stain on the floor.</summary>
    private static void Heat(SKCanvas c, Crowd run)
    {
        if (!run.Done) return;
        var most = Math.Max(8, run.Heat.Max());
        using var map = new SKBitmap(run.Cols, run.Rows, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (var y = 0; y < run.Rows; y++)
            for (var x = 0; x < run.Cols; x++)
            {
                var k = MathF.Sqrt(run.Heat[y * run.Cols + x] / most);
                map.SetPixel(x, y, Ink.Mix(Ink.Orange, Ink.Red, k).WithAlpha((byte)(k * 170)));
            }

        using var picture = SKImage.FromBitmap(map);
        using var p = new SKPaint();
        c.DrawImage(picture, new SKRect(0, 0, (float)(run.Cols * Crowd.HeatCell), (float)(run.Rows * Crowd.HeatCell)), new SKSamplingOptions(SKFilterMode.Linear), p);
    }

    private void Walls(SKCanvas c, PlanViewModel vm, float w, float h, Layout? trying)
    {
        using var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = .16f, Color = Ink.Bone };
        c.DrawRect(-.08f, -.08f, w + .16f, h + .16f, p);
        var room = vm.Room;
        for (var i = 0; i < room.Doors.Length; i++)
        {
            var d = room.Doors[i];
            var (x, y) = room.DoorMiddle(d);
            var (outX, outY) = Layout.Outward(d.Side);
            float ox = (float)outX, oy = (float)outY;
            float half = (float)d.Width / 2, mx = (float)x + ox * .08f, my = (float)y + oy * .08f, tx = Math.Abs(oy), ty = Math.Abs(ox);
            var opening = trying is not null && i < trying.Doors.Length && trying.Doors[i].Open && !d.Open;
            p.Color = d.Open ? Ink.Night : opening ? Ink.Teal : Ink.Red;
            p.StrokeWidth = d.Open ? .2f : .16f;
            c.DrawLine(mx - tx * half, my - ty * half, mx + tx * half, my + ty * half, p);
            if (d.Open)
            {
                // Two leaves, folded back against the wall outside.
                p.Color = i == vm.PickedDoor ? Ink.Teal : Ink.Soft;
                p.StrokeWidth = .06f;
                foreach (var s in new[] { -1, 1 }) c.DrawLine(mx + tx * half * s, my + ty * half * s, mx + tx * half * s + ox * Math.Min(half, .8f), my + ty * half * s + oy * Math.Min(half, .8f), p);
            }

            if (i == vm.PickedDoor)
            {
                p.Color = Ink.Teal;
                p.StrokeWidth = .05f;
                c.DrawRoundRect(new(mx - tx * (half + .14f) - ty * .2f, my - ty * (half + .14f) - tx * .2f, mx + tx * (half + .14f) + ty * .2f, my + ty * (half + .14f) + tx * .2f), .1f, .1f, p);
            }

            // How many have come through so far.
            var n = 0;
            if (d.Open) for (var k = 0; k < vm.Run.Count; k++) if (vm.Run.LeftAt[k] <= vm.Time && vm.Run.LeftBy(k) == i) n++;
            using var text = new SKPaint { IsAntialias = true, Color = d.Open ? Ink.Bone : Ink.Red };
            // Letter spacing is kept in whole units, so letters half a unit tall are set large and drawn small.
            using var font = new SKFont(Fonts.Tall, d.Open ? 50 : 36);
            var words = d.Open ? n.ToString() : "locked";
            var width = font.MeasureText(words) / 100;
            // Beside the opening, clear of the people walking out.
            float lx = mx + ox * .55f + tx * (half + .28f + width / 2), ly = my + oy * .5f + ty * (half + .42f);
            if (d.Side is Side.Left or Side.Right) lx = mx + ox * .5f;
            c.Save();
            c.Translate(lx - width / 2, ly + .17f);
            c.Scale(.01f);
            c.DrawText(words, 0, 0, font, text);
            c.Restore();
        }
    }

    private static void People(SKCanvas c, PlanViewModel vm)
    {
        var run = vm.Run;
        if (run.Frames.Count == 0) return;
        var at = Math.Min(vm.Time / Crowd.FrameEvery, run.Frames.Count - 1);
        var f = (int)at;
        float k = at - f;
        var a = run.Frames[f];
        var b = run.Frames[Math.Min(f + 1, run.Frames.Count - 1)];
        using var p = new SKPaint { IsAntialias = true };
        for (var i = 0; i < run.Count; i++)
        {
            int o = i * 5;
            float x, y, ex = a[o + 2], ey = a[o + 3], fade = 1;
            if (float.IsNaN(a[o]))
            {
                // Out, and strolling off into the evening.
                var since = vm.Time - run.LeftAt[i];
                if (since > 1.2f) continue;
                var last = run.Frames[Math.Clamp((int)MathF.Ceiling(run.LeftAt[i] / Crowd.FrameEvery) - 1, 0, run.Frames.Count - 1)];
                if (float.IsNaN(last[o])) continue;
                (x, y, ex, ey, fade) = (last[o] + last[o + 2] * since * 1.2f, last[o + 1] + last[o + 3] * since * 1.2f, last[o + 2], last[o + 3], 1 - since / 1.2f);
            }
            else if (float.IsNaN(b[o])) (x, y) = (a[o] + ex * k * .12f, a[o + 1] + ey * k * .12f);
            else (x, y) = (a[o] + (b[o] - a[o]) * k, a[o + 1] + (b[o + 1] - a[o + 1]) * k);

            var body = Ink.Lost(a[o + 4]).WithAlpha((byte)(255 * Math.Clamp(fade, 0, 1)));
            c.Save();
            c.Translate(x, y);
            if (ex != 0 || ey != 0) c.RotateRadians(MathF.Atan2(ey, ex));
            p.Color = body;
            c.DrawOval(0, 0, .13f, .23f, p); // shoulders
            p.Color = Ink.Mix(body, Ink.Night, .45f).WithAlpha(body.Alpha);
            c.DrawCircle(.02f, 0, .1f, p); // head
            c.Restore();
        }
    }

    private void Ruler(SKCanvas c, Size area)
    {
        using var p = new SKPaint { IsAntialias = true, Color = Ink.Soft, StrokeWidth = 1.5f };
        using var font = new SKFont(Fonts.Plain, 13);
        float x = Math.Max(14, _left), y = (float)area.Height - 12;
        c.DrawLine(x, y, x + _scale, y, p);
        c.DrawLine(x, y - 4, x, y + 4, p);
        c.DrawLine(x + _scale, y - 4, x + _scale, y + 4, p);
        c.DrawText("1 m", x + _scale + 8, y + 4.5f, font, p);
    }
}
