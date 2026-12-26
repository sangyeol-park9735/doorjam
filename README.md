# Doorjam

Ring the bell before the guests arrive.

A floor plan with a crowd in it. Draw a room, seat the people, ring the bell, and see how long it takes to empty and where people get stuck. One button tries every single change and names the one that helps most.

Started on 27 December 2026 for UNO TANK. Built with [Uno Platform](https://platform.uno): one project for the browser (WebAssembly) and the desktop.

## Run

.NET 10 SDK. For the browser, add the `wasm-tools` workload.

```
cd src/Doorjam
dotnet run -f net10.0-desktop
```

Static files for the web:

```
dotnet publish -f net10.0-browserwasm -c Release -o publish -p:WasmShellWebAppBasePath=./
```

Serve `publish/wwwroot`. Tests: `dotnet test` in `tests/Doorjam.Core.Tests`.

## Code

| Folder | Contents |
|---|---|
| `src/Doorjam.Core` | `Layout` (the room and its link), `Field` (distance to each door), `Crowd` (the people), `Advice` (the search). No UI. |
| `src/Doorjam/Views` | `PlanCanvas` and `CurveCanvas`, both `SKCanvasElement`. |
| `src/Doorjam/ViewModels` | Playback, editing, numbers. |
| `tests/Doorjam.Core.Tests` | Door flow, walking speed, furniture, stuck crowds, links, and whether the advice holds up on new crowds. |

## Limits

It compares layouts. Chairs are drawn but do not block anyone, so real rooms are slower. It is not a fire safety assessment.

The crowd follows the collision-free speed model of Tordeux, Chraibi and Seyfried (2016), with its spacing set so that doors pass a realistic number of people.

## Made with

Claude Code (Claude Opus 5.6) and the Uno Platform docs MCP. No AI and no network calls inside the app.

## Licences

Code: MIT, see `LICENSE`. Fonts: Barlow and Barlow Condensed, SIL Open Font License 1.1, see `licenses`.
