# Doorjam: code for Step 1

Doorjam is a floor plan with a crowd in it. New project, started on December 27, 2026.

## Uno.Sdk, one project (src/Doorjam/Doorjam.csproj)

```xml
<Project Sdk="Uno.Sdk">
  <PropertyGroup>
    <TargetFrameworks>net10.0-browserwasm;net10.0-desktop</TargetFrameworks>
    <UnoSingleProject>true</UnoSingleProject>
    <UnoFeatures>
      Skia;
      Mvvm;
    </UnoFeatures>
```

`global.json`: `"msbuild-sdks": { "Uno.Sdk": "7.0.22" }`

## The plan sits in the XAML page (src/Doorjam/MainPage.xaml)

```xml
<Grid x:Name="PlanHands" Background="Transparent">
  <v:PlanCanvas x:Name="Plan" Margin="6" AutomationProperties.AutomationId="Plan"
                AutomationProperties.Name="The room from above. Tap a table or a door to hold it, then drag it or use the arrow keys. Space rings the bell." />
</Grid>
```

## Drawn in metres on an SKCanvasElement (src/Doorjam/Views/PlanCanvas.cs)

The canvas is scaled once. After that every coordinate is a metre.

```csharp
protected override void RenderOverride(SKCanvas canvas, Size area)
{
    // ...
    _scale = Math.Min((float)area.Width / (w + 2 * air), (float)area.Height / (h + 2 * air));
    canvas.Translate(_left, _top);
    canvas.Scale(_scale);
    // ...
    Heat(canvas, vm.Run);
    // tables, the change being tried, walls, people
}
```

## One person, one step (src/Doorjam.Core/Crowd.cs)

Your speed is the gap in front of you divided by the time you like to keep. That one line makes the queues.

```csharp
_v[i] = MathF.Min(_still[i] > 1 ? .4f : _pace[i], MathF.Max(0, gap / Headway));
```

## The search hands the screen back (src/Doorjam.Core/Advice.cs)

Browser code has one thread, so the search works for a few milliseconds and returns. The people keep moving while it thinks.

```csharp
public void Work(double ms)
{
    var clock = System.Diagnostics.Stopwatch.StartNew();
    while (!Done && clock.Elapsed.TotalMilliseconds < ms)
    {
        var i = Now;
        _crowd ??= new Crowd(_ideas[i].Room, _runs[i] + 1, record: false);
        for (var k = 0; k < 8 && !_crowd.Done; k++) _crowd.Step();
        // ...
    }
}
```

Tools: Claude Code (Claude Opus 5.6), Uno Platform docs MCP.
