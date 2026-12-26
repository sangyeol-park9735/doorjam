using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Input;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;
using Windows.System;

namespace Doorjam.Views;

/// <summary>How many people are still inside, second by second. It is also the scrubber.</summary>
public sealed partial class CurveCanvas : SKCanvasElement
{
    private const float PadLeft = 14, PadRight = 48, PadTop = 26, PadBottom = 24;
    private PlanViewModel? _vm;
    private Panel? _hands;
    private bool _held;
    private float _span = 30;

    public CurveCanvas()
    {
        IsTabStop = true;
        SizeChanged += (_, _) => Invalidate();
        KeyDown += (_, e) =>
        {
            if (_vm is null) return;
            if (e.Key is VirtualKey.Left or VirtualKey.Right) { _vm.Playing = false; _vm.Time += e.Key == VirtualKey.Left ? -.5f : .5f; }
            else if (e.Key == VirtualKey.Space) _vm.PlayCommand.Execute(null);
            else return;
            e.Handled = true;
        };
    }

    public void Attach(PlanViewModel vm)
    {
        _vm = vm;
        vm.Drawn += Invalidate;
    }

    public void ListenOn(Panel hands)
    {
        _hands = hands;
        hands.ManipulationMode = ManipulationModes.None;
        hands.PointerPressed += (_, e) => { _held = true; hands.CapturePointer(e.Pointer); Focus(FocusState.Pointer); To(e); };
        hands.PointerMoved += (_, e) => { if (_held) To(e); };
        hands.PointerReleased += (_, _) => _held = false;
        hands.PointerCanceled += (_, _) => _held = false;
        hands.PointerCaptureLost += (_, _) => _held = false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    private void To(PointerRoutedEventArgs e)
    {
        if (_vm is null) return;
        _vm.Playing = false;
        _vm.Time = (float)(e.GetCurrentPoint(this).Position.X - PadLeft) / ((float)ActualWidth - PadLeft - PadRight) * _span;
        e.Handled = true;
    }

    protected override void RenderOverride(SKCanvas c, Size area)
    {
        if (_vm is not { } vm) return;
        float w = (float)area.Width - PadLeft - PadRight, h = (float)area.Height - PadTop - PadBottom, floor = PadTop + h;
        var want = Math.Max(vm.Before?.Seconds ?? 0, vm.Run.Done ? vm.Run.LastOut : Math.Max(vm.Run.Time, _span)) * 1.04f;
        _span = Math.Max(10, want);
        float people = Math.Max(1, Math.Max(vm.Run.Count, vm.Before?.Room.People ?? 0));
        SKPoint At(float t, float n) => new(PadLeft + t / _span * w, floor - n / people * h);

        using var p = new SKPaint { IsAntialias = true, Color = Ink.Line, StrokeWidth = 1 };
        using var words = new SKFont(Fonts.Plain, 13);
        using var tall = new SKFont(Fonts.Tall, 20);
        c.DrawLine(PadLeft, floor, PadLeft + w, floor, p);
        for (var t = 10; t < _span; t += 10)
        {
            c.DrawLine(At(t, 0).X, floor, At(t, 0).X, floor + 5, p);
            p.Color = Ink.Soft;
            c.DrawText($"{t} s", At(t, 0).X - 10, floor + 19, words, p);
            p.Color = Ink.Line;
        }

        if (vm.Before is { } was)
        {
            using var old = Path(was.InsideAt, was.Seconds, out var end);
            p.Style = SKPaintStyle.Stroke;
            p.StrokeWidth = 2;
            p.Color = Ink.Soft;
            p.PathEffect = SKPathEffect.CreateDash([6, 5], 0);
            c.DrawPath(old, p);
            p.PathEffect = null;
            p.Style = SKPaintStyle.Fill;
            if (was.Trapped == 0)
            {
                p.Color = Ink.Soft;
                c.DrawCircle(end.X, floor, 4, p);
                // Said above the line, in the open space to the right of it, when there is room beside the new time.
                var far = vm.Run.Done ? Math.Abs(end.X - At(vm.Run.LastOut, 0).X) : 0;
                if (far > 74 && end.X + 44 < area.Width) c.DrawText($"was {was.Seconds:0} s", end.X - 24, floor - 14, words, p);
            }
        }

        var run = vm.Run;
        using (var line = Path(run.InsideAt, run.Done && run.Trapped == 0 ? run.LastOut : run.Time, out var end))
        {
            using var under = new SKPath(line);
            under.LineTo(end.X, floor);
            under.LineTo(PadLeft, floor);
            under.Close();
            p.Style = SKPaintStyle.Fill;
            p.Color = Ink.Teal.WithAlpha(46);
            c.DrawPath(under, p);
            p.Style = SKPaintStyle.Stroke;
            p.StrokeWidth = 3;
            p.Color = Ink.Teal;
            c.DrawPath(line, p);
            p.Style = SKPaintStyle.Fill;
            if (run.Done && run.Trapped == 0) Flag(end, $"{run.LastOut:0} s", Ink.Teal, vm.Before is { } b && b.Seconds >= run.LastOut);
        }

        // The hand of the clock.
        var i = Math.Clamp((int)(vm.Time / Crowd.FrameEvery), 0, run.InsideAt.Count - 1);
        var inside = run.InsideAt[i];
        var now = At(Math.Min(vm.Time, run.Done && run.Trapped == 0 ? run.LastOut : _span), inside);
        p.Color = Ink.Bone;
        p.StrokeWidth = 2;
        c.DrawLine(now.X, PadTop - 6, now.X, floor, p);
        c.DrawCircle(now, 6, p);
        var label = inside == 0 ? "everyone is out" : $"{inside} still inside";
        var wide = words.MeasureText(label);
        c.DrawText(label, now.X + 8 + wide > area.Width - 4 ? now.X - wide - 8 : now.X + 8, PadTop - 9, words, p);

        void Flag(SKPoint end, string text, SKColor colour, bool left)
        {
            p.Color = colour;
            c.DrawCircle(end.X, floor, 4, p);
            c.DrawText(text, left ? end.X - tall.MeasureText(text) - 9 : end.X + 7, floor - 7, tall, p);
        }

        SKPath Path(IReadOnlyList<int> inside, float until, out SKPoint end)
        {
            var path = new SKPath();
            path.MoveTo(At(0, inside[0]));
            for (var k = 1; k < inside.Count && k * Crowd.FrameEvery <= until + .05f; k++) path.LineTo(At(k * Crowd.FrameEvery, inside[k]));
            end = path.LastPoint;
            return path;
        }
    }
}
