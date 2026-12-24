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
2. Compiles `CaterpillarOverlay.cs` into `CaterpillarOverlay.exe` in the same folder.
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

To put a picture on the body, click **Picture** to open the picture editor, then **Choose a picture**. PNG, JPEG, BMP, GIF and TIFF files work. In the caterpillar outline:

- Drag the picture to move it.
- Drag a corner, use the **Size** slider or turn the mouse wheel to resize it.
- Drag the round handle or use the **Rotate** slider to rotate it. Hold Shift while dragging for 15° steps.
- **Fill body** covers the whole body, **Show all** fits the whole picture on it, and **Remove** goes back to a plain colour.

The colour you chose shows wherever the picture doesn't reach, and through any transparent parts. The picture turns around with the caterpillar, so writing on it reads backwards when it walks to the right.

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

Each custom caterpillar gets a button in the menu. Click the button to remove it. Custom caterpillars and other settings are not saved, so they are gone when you exit.

### Food

- Apples appear by themselves from time to time while there are no sandwiches. One caterpillar eats an apple at a time.
- Sandwiches come from you. Two caterpillars can share one, starting from opposite ends. If one is interrupted, its bites stay and the next caterpillar carries on from there.

## How the code works

Everything is in one C# file, `CaterpillarOverlay.cs`, using WPF for the overlay and Windows Forms for the tray icon and screen colour picker. All the built-in artwork is drawn in code, so there are no image files.

| Part | What it does |
| --- | --- |
| `TraitFlags`, `MonsterPreset`, `Monster` | Personality traits, the look of a caterpillar, and its current state |
| `Platform`, `FoodItem`, `Particle` | Surfaces to walk on, apples and sandwiches, and tears, crumbs, Zzz and sparkles |
| `NativeMethods` | Windows API calls |
| `PlatformScanner` | Finds the surfaces on your screen |
| `ColorWheelControl`, `ScreenColorPicker`, `BodyPicture`, `PictureEditor`, `MiniCaterpillarPreview`, `CustomCaterpillarDialog` | The caterpillar designer |
| `MainWindow` | The overlay, menu, tray icon, mouse handling, simulation and drawing |
| `Program` | Entry point |

`PlatformScanner` uses two background threads. A fast one tracks window positions, so caterpillars stay on a window while you drag it. A slower one uses UI Automation and child windows to find controls inside the frontmost windows, plus the taskbar and desktop icons. If it finds fewer than four surfaces, it adds three invisible ledges so there is still somewhere to walk.

On each rendered frame, `MainWindow` takes the latest surfaces, updates the food, caterpillars and particles, and redraws. Each caterpillar is always in one of seven states: `walk`, `idle`, `jump`, `eat`, `sleep`, `cry` or `drag`. Its traits adjust how it behaves in them.

The app reads window positions and control outlines only to find surfaces, and samples screen pixels only while you are using **Pick from screen**. It opens a picture file only when you choose one. It has no networking code and writes no files.

## License

Released under [CC0 1.0 Universal](LICENSE).
