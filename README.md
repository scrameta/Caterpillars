# Caterpillars

Caterpillars take over your desktop.

Caterpillars is a small Windows desktop toy. Animated caterpillars walk along the tops of your windows, toolbars, buttons, taskbar and desktop icons, jump between them, trip off edges, take naps and eat the snacks they find. You can pick them up and throw them, feed them sandwiches, and design your own.

The overlay is transparent and click-through, so you can keep using the computer underneath. Only the caterpillars, the sandwiches and the menu respond to the mouse.

## Requirements

- Windows
- .NET Framework 4.x, including its bundled C# compiler (`csc.exe`, looked up in `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319`, then `Framework\v4.0.30319`)

There are no packages to install, and you don't need Visual Studio.

## Running it

Download or clone the repository, then double-click `RunCaterpillars.bat`. The script:

1. Closes any copy of `CaterpillarOverlay.exe` that is already running and deletes the old build.
2. Compiles `CaterpillarOverlay.cs` into `CaterpillarOverlay.exe` in the same folder. It builds twice: the icon is stored in the code, so the first build writes it to a temporary file for the second one to use. The window says whether the icon was added, and why if it was not.
3. Starts it. If the build fails, the window stays open with the compiler error.

Once it is built, you can also start `CaterpillarOverlay.exe` directly.

## Using it

Three caterpillars (Pink, Yellow and Green) appear at startup, along with a caterpillar icon in the notification area of the taskbar.

**Tray icon**

- Left-click to show or hide the menu.
- Right-click for **Show / Hide Menu**, **Feed Sandwich**, **Turn OFF / Turn ON** and **Exit**.

**Menu**

- **ON / OFF** pauses and hides the caterpillars, or brings them back.
- **Feed** drops a sandwich. Click it again for more, up to 15 at a time.
- The coloured circles add or remove the built-in caterpillars. Hover over one to see its personality.
- **Configure your own caterpillar** opens the designer.
- **Parachutes**, when ticked, saves caterpillars from long falls, whether you dropped them or they tripped off an edge. They tumble a little, then a parachute opens and floats them down. After landing they drag it along the ground for a moment, then turn round and walk back over it to collect it. Short drops need no parachute, though now and then a caterpillar slips through the edge it lands on and has a long fall after all. The ones you drop don't cry.
- Drag the `::` grip to move the menu. The **–** button hides it and the **X** button exits the app.

**Mouse**

- Drag a caterpillar to pick it up, and let go while moving to throw it.
- Drag a sandwich to move it. It falls to the nearest surface below.

### Built-in caterpillars

| Caterpillar | Personality | On at startup |
| --- | --- | --- |
| Pink | Classic: slows down and worries near edges | Yes |
| Yellow | Fearless: bold jumps, calm at edges | Yes |
| Green | Slow and sleepy, bolts from the mouse | Yes |
| Blue | Zoomy: walks and hops fast, rarely pauses | No |
| Purple | Follows your mouse and stays near it | No |
| Orange | Foodie: sprints to snacks and eats fast | No |
| Red | Climber: loves high toolbars and window tops | No |
| White | Floaty: low-gravity jumps and soft landings | No |

### Designing your own

In the designer you can set a name, choose a colour, and combine any of the characteristics below, with a live preview. Choose the colour with the wheel and brightness slider, or with **Pick from screen**, which takes it from anything you can see. Click to use a colour, or press Esc or right-click to cancel.

| Characteristic | Effect |
| --- | --- |
| Fearless | Never worried near ledges, takes bolder jumps |
| Slow | Slow walking and slow-motion jumps |
| Sleepy | Curls up for naps with floating Zzz |
| Mouse-shy | Bolts away from your mouse |
| Zoomy | Fast runner and energetic jumper |
| Cursor buddy | Follows and hangs out near your mouse |
| Foodie | Sprints to snacks and eats fast |
| Climber | Prefers high toolbars and window tops |
| Floaty | Low-gravity jumps and soft landings |
| Clumsy | Trips off edges and tumbles more often |
| Friendly | Likes hanging out near other caterpillars |
| Child | Smaller, with quicker steps |
| Bouncy | Does extra little hops when landing |
| Dramatic | Cries easily from small drops, with extra tears |
| Sparkly | Shimmers with star sparkles |
| Glow | Shines light all around. Strong colours turn neon, light ones stay light |

Each custom caterpillar gets a button in the menu. Click the button to remove it, or the pencil on it to change its name, colour and characteristics. The caterpillar changes where it is.

To keep one you like, tick **Save to my library** in the designer, either when you make it or later with the pencil. Changes you make with the pencil to a saved caterpillar are saved too, and unticking the box takes it out of the library. Next time, press **Choose from library** in the designer and click a saved caterpillar to fill everything in, then change what you like or spawn it as it is. The **x** on a saved caterpillar removes it from the library.

Caterpillars you don't save, and other settings, are gone when you exit. The library is kept in `%APPDATA%\Caterpillars\library.txt`, so it survives rebuilding or moving the app.

### Food

- Apples appear by themselves from time to time while there are no sandwiches. One caterpillar eats an apple at a time.
- Sandwiches come from you. Two caterpillars can share one, starting from opposite ends. If one is interrupted, its bites stay and the next caterpillar carries on from there.

## How the code works

Everything is in one C# file, `CaterpillarOverlay.cs`, using WPF for the overlay and Windows Forms for the tray icon and screen colour picker. All the artwork in the app is drawn in code, and the icon of the `.exe` is stored in the code as text, so there are no image files.

| Part | What it does |
| --- | --- |
| `TraitFlags`, `MonsterPreset`, `Monster` | Personality traits, the look of a caterpillar, and its current state |
| `Platform`, `FoodItem`, `Particle` | Surfaces to walk on, apples and sandwiches, and tears, crumbs, Zzz and sparkles |
| `NativeMethods` | Windows API calls |
| `PlatformScanner` | Finds the surfaces on your screen |
| `ColorWheelControl`, `ScreenColorPicker`, `GlowArt`, `MiniCaterpillarPreview`, `CustomCaterpillarDialog` | The caterpillar designer |
| `SavedCaterpillar`, `CaterpillarLibrary`, `LibraryDialog` | The library of saved caterpillars |
| `MainWindow` | The overlay, menu, tray icon, mouse handling, simulation and drawing |
| `Program` | Entry point |
| `ExeIcon` | The icon of the `.exe`, as base64 |

`PlatformScanner` uses two background threads. A fast one tracks window positions, so caterpillars stay on a window while you drag it. A slower one uses UI Automation and child windows to find controls inside the frontmost windows, plus the taskbar and desktop icons. If it finds fewer than four surfaces, it adds three invisible ledges so there is still somewhere to walk.

On each rendered frame, `MainWindow` takes the latest surfaces, updates the food, caterpillars and particles, and redraws. Everything that moves has a small layer of its own, so Windows only repaints the parts of the screen that changed. Each caterpillar is always in one of nine states: `walk`, `idle`, `jump`, `eat`, `drink`, `sleep`, `cry`, `drag` or `float`. Its traits adjust how it behaves in them.

The app reads window positions and control outlines only to find surfaces, and looks at the pixels on your screen to check which of those edges can really be seen, and while you are using **Pick from screen**. The pixels are never kept or sent anywhere. It has no networking code and writes no files, apart from your library of saved caterpillars and the temporary icon file while it is being built.

## License

Released under [CC0 1.0 Universal](LICENSE).
