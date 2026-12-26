# Doorjam

**Ring the bell before the guests arrive.**

Your room has a slowest door. Doorjam finds it.

Draw the floor plan, seat the people, ring the bell. Everyone gets up and leaves. The floor turns red where they had to stand and wait, and the clock stops when the room is empty.

The first room is a dinner for 64. It empties in 38 seconds, because 52 people leave by the door they came in through. The fix isn't a table. Tell everyone there's a second door and the room empties in 24.

## What it does

- **Rings the bell.** Every person walks, queues and picks a door. Scrub the timeline to any second.
- **Lets you move things.** Drag a table, widen a door, lock one, add a wall or a pillar. The crowd walks again as soon as you let go, and the new time appears next to the old one.
- **Finds the best single change.** One button tries every table a step each way, every door wider, every locked door open. The promising ones run again with a different crowd, so a lucky run doesn't win. When nothing helps, it says so.
- **Starts with four rooms.** A dinner, a classroom, a gig for 150, and a workshop with a locked door.
- **Fits in a link.** The whole room is in the address. No account, no upload.

Mouse, finger or keyboard. Phone or wide screen.

## Uno Platform

- One Uno Platform single project for WebAssembly and desktop. Uno.Sdk 7.0.22, .NET 10, Skia renderer.
- The plan and the timeline are two `SKCanvasElement` controls inside a XAML page. They take focus, keys and pointers like any other control.
- The rest is WinUI XAML: `x:Bind`, an `AdaptiveTrigger` for the phone layout, CommunityToolkit.Mvvm.
- The simulation is a plain .NET library with no UI in it. The browser, the desktop and the tests run the same code.
- The coding agent looked things up through the Uno Platform docs MCP.

## Can you trust the number?

For comparing two layouts, yes. As a promise, no.

People follow a published model of pedestrian movement (the collision-free speed model, Tordeux, Chraibi and Seyfried, 2016). In the tests, a 90 cm door lets through 1.8 people a second. The advice was checked against new crowds the search had never seen: telling everyone about the other door took the dinner from 37.1 to 24.6 seconds on average, and the gig from 50.0 to 27.9.

Chairs are drawn but don't get in the way, so a real room is slower. It is not a fire safety assessment, and the app says that on the page.

## AI tools used

- **Claude Code** with **Claude Opus 5.6**: the code, the tests, the drawing code, the text in the app and this description, from a brief.
- **Uno Platform docs MCP**: documentation search and fetch while building.
- **Kokoro**, an open speech model run locally: the voice in the video.

There is no AI in the app itself.

## Credits

Fonts: Barlow and Barlow Condensed, SIL Open Font License. Music in the video: "Daily Beetle" by Kevin MacLeod (incompetech.com), CC BY 4.0.
