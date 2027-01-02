# Ostrich Farm

A living 3D farm for a Twitch stream in which every chatter is an ostrich.
Made by **TooManyHooks**.

![The Welcome page](docs/welcome.jpg)

**Version 1.1.0.** Webcam, OBS control, lasting destruction, achievements and mini-games are not built yet. What was tested and what was not is in `docs/PHASE_1_REPORT.md`.

## Install (Windows 10 or 11, 64-bit)

Download **OstrichFarm-Setup** from [Releases](https://github.com/HeaftyBovine/Ostrich-Farm-Streaming/releases) and open it. Nothing else has to be installed. The installer is not signed, so Windows may show "Windows protected your PC": choose **More info**, then **Run anyway**.

There is also a portable .zip: unzip it anywhere and start **OstrichFarm.exe**. Your ostriches and settings are in `%APPDATA%\OstrichFarm` in both cases, also after removing the program.

**Updates:** the app looks for a newer version once a day and asks before downloading it. Switch that off under **App and storage** > **Updates**. The update log is on the Welcome page.

**Reports and suggestions:** the **Feedback** page, or the link on the Welcome page.

### From the source code

1. Install the **.NET 10 SDK (x64)**: https://dotnet.microsoft.com/download/dotnet/10.0
2. Download **Godot 4.8, the .NET build**, for Windows: https://godotengine.org/download/windows
3. Unzip Godot into the `godot` folder here. The `.exe` and the `GodotSharp` folder must stay together.
4. Double-click **Start Ostrich Farm.bat**. The first start builds the app and imports the models, and needs internet access.

How to publish a version: `docs/RELEASING.md`.

## Welcome screen

It shows whether you are live, with a button to look again. How often it looks by itself is under **Twitch and OBS** > **Live check**. **Open the Farm** loads everything and follows your chat. When your stream ends, the farm empties and the welcome screen returns. You can also open the farm before you go live: it stays open, and whoever was there before the stream goes home when it starts.

The picture beside the wall is alive but is not the farm: a few ostriches on simple routes, clouds and the windmill. Click the one on the fence. It rests while another window is in front and is gone while the farm is open.

Then two windows are open: **Ostrich Farm Control** (yours) and **Ostrich Farm Broadcast** (for OBS). **Dashboard** > **Reset session** sends everyone home until they chat again.

## Colors of the app

![The eight themes](docs/themes.jpg)

**App and storage** > **Colors**: Charcoal, Midnight, Barn red, Meadow, Savanna, Dusk, Daylight and High contrast. The accent color follows the world on screen, belongs to the theme, or is your own; the app makes it lighter or darker until it can be read. **Small movements** switches off the Welcome animation and the fades. Your stream looks the same with every theme.

## First look

Control window > **Developer tools** > **Add 50**. Ostriches come in through the gate on the right. Click one in the preview to see what it is thinking.

## Connect Twitch

**Twitch and OBS** > **Twitch** in the control window. Once: register an application in your own name at https://dev.twitch.tv/console/apps (redirect URL `http://localhost`, category Application Integration, client type **Public**) and paste its **Client ID**. Then **Sign in with Twitch**, compare the code in your browser and approve. After that it connects by itself.

- Chatters get an ostrich. Subs, resubs, gifts, raids, bans and channel points arrive live.
- Never paste a client secret, password or token into the app. None is needed.
- **Redeems** > **Keep these rewards on my channel** creates and updates the rewards on Twitch. It is off until you switch it on, and never touches rewards you made yourself. Needs Affiliate or Partner.
- **Is everything working?** on the same page shows each kind of event, and sends test events through the app.
- **Accounts that never get an ostrich** is on the same page. Your own account is put at its front when you sign in, before the common bots. Take it out if you want an ostrich yourself: it wears the Broadcaster plate and arrives like every other plated ostrich.

## More controls

- **Send to Fence** (Ostriches > Now): next on the fence, ahead of everybody in line.
- **Do it** (same page): the ostrich keeps doing that until **Free**, or until it goes home for being inactive.
- **Redeems**: change prices, switch rewards off, add your own, remove any. A reward can give an item the viewer types, a random one, a certain one, a nameplate, a turn on the fence, an action, another world, or a look for their ostrich.
- **Activity**: **Add column**, then the funnel to choose what it shows. Click its name to rename it, the cross to delete it. Drag the six dots to move it.
- **Panels**: drag the gaps between navigation, preview, activity and settings to resize them, and double-click a gap for the normal size. Click a heading in the navigation to fold it. Everything is remembered.
- **Dashboard**: drag the six dots beside a heading to change the order.
- Click an ostrich in the preview to select it. Pages that ask for a name fill it in and stay open; others lead to **Ostriches**. A double click always does.
- **App and storage** > **When the farm opens**: whether the broadcast window and the overlay window open by themselves. At first only if they were open last time.
- **App and storage** > **Performance**: hide the farm preview, and stop measuring time and load. Without preview, broadcast window and OBS source the farm is not drawn at all.
- **Find a setting** is at the bottom of the navigation. **Find Ostrich** above it selects a chatter by a few letters of the name.
- Hold the mouse button on the **selected ostrich** in the preview to pick it up and carry it.
- Friends, mentions and chatty ostriches: **Events** > **Social**, and **Ostriches** > **Friends**.
- **App and storage** > **Close to system tray**: the close button puts Ostrich Farm next to the clock and everything keeps running. Click the icon, or start Ostrich Farm again, to bring it back.
- **Scenes** > **Shortcuts**: any key with Ctrl, Alt or Shift for each preset. On Windows they also work while a game is in front.
- **Worlds** > **Signs** and **Fonts**: click a sign in the preview to change its text, size, font, colours and place, or add your own. Fonts for names, bubbles and signs, including those installed in Windows.
- The vehicle has a secret page that is in no menu and no search. Click the **vehicle** in the preview, then **Drive**: W A S D or arrows, Space to slide, Esc to stop, or a controller. It breaks fences, knocks over props, pushes barrels and crates and bounces ostriches. All of it is undone when the world changes.
- A chatter who is **banned or timed out** on Twitch is abducted by a UFO.
- Chat: `!lurk` lies down in the barn until the next message. **Put to bed** (Ostriches > Now) does the same.
- **Climb the barn**, **Dance**, **Run** and **Fence Time** are rewards under **Redeems**. How long an ostrich stays on the barn is under **Events** > **Barn**.
- Chat bubbles: **Events** > **Bubbles**.
- Who goes to bed, who goes home, and who makes room: **Dashboard** > **Population**.
- **Change the world** lets a viewer type the name of a world for 5000 points. Afterwards nobody can change it for two minutes; those points go back. A change waits for the ostrich on the fence, a minute at most. **New look for my ostrich** is also there, switched off at first.

## Automatic camera and fence shows

- An ostrich with a nameplate walks in: the camera goes to **Gate** for 8 seconds. **Events** > **Arrivals** can show everybody instead, and lets the fence wait for them.
- Someone subscribes, resubscribes or gifts: the camera goes to **Foreground**, and their ostrich jumps on the front fence for 30 seconds with their message in a speech bubble. One at a time, the others wait in line. Arrivals are skipped until the line is empty, unless you choose **Pause and show them**. The time on the fence then stands still, for a minute per turn at most.
- Afterwards the camera returns to your own view. Move it yourself during a shot and it stays with you.
- **Sound on arrival**, in the same place: one sound for everybody, or a melody for each chatter that is theirs alone. A sound for a single ostrich is under **Ostriches** > **Cosmetics**. It plays in OBS or the overlay window, or from the app itself if neither is open.
- Times, presets, text size and blocked words are under **Events**, tests under **Developer tools** > **Events**.

- While somebody is on the fence, everyone else and their names fade. How much is under **Events** > **Fade everyone else**.

## Overlays: alerts over the stream

The **Overlays** page lists what happens for follows, subs, resubs, gifts, bits, raids, channel points, first visits and UFO abductions. Each row has a test, an on/off switch and **Editor**. Click the row to say when the alert appears and how long it stays. Alerts you added can be deleted; the included ones can only be switched off.

The **Editor** holds everything you see and hear:

- a **sound**: one of nine included, a file on your computer, or a link to a sound file
- a **picture or GIF**: a file or a link
- a **video**: a YouTube link, a direct link, or a file. **Show the video** off plays only its sound
- **text** with details such as `{name}`, `{viewers}`, `{length}`, `{streak}`, `{tier}`, `{gifts}`, `{bits}`, `{message}`
- the chatter's **ostrich as a talking head**, in its own colors and cosmetics

Text can be bold, italic, underlined, raised or lowered, with its own font, size and color for single words. **Capsules** put a text in a speech bubble, cloud, wooden sign, ribbon, comic burst, card, framed board, ticket, or a picture of yours (PNG, SVG). They grow with the text. The **Backdrop** puts one of them behind the whole alert. Drag and resize every part. Add several alerts for one event with a minimum, for example a bigger show for raids from 100 viewers.

**Your own channel point redeems**, the ones you made on Twitch yourself, can be added further down by name or from a list. They are counted, listed under Activity and get an alert each. Nothing on your channel is changed.

Some YouTube videos do not allow playback on other pages; the alert then says so. Alerts for follows need one more Twitch permission, so a sign-in from version 0.7 or earlier has to be repeated once.

## Only their own words

An ostrich stands for a real chatter, so it never says anything that chatter did not write. Subs without a message get no speech bubble, the beak of the talking ostrich moves only while the viewer's own message is on screen, and tests with a text use an invented viewer.

## Worlds

- **Worlds**: 28 looks for the farm, thirteen genres and fifteen holidays. Click a picture to change. Each world has its own transition, and ostriches carry on through it.
- **When the farm opens** on the same page: start in the world used last, or always in one you choose.
- **Worlds** > **Game Link**: tie an `.exe` to a world. Pick a running program, browse for the file, or type its name, choose a world, and press **Add program**. The world comes when the program runs and your own returns when it closes. If several are open, the one in front decides.
- **Worlds** > **Light**: time of day and day length. Only shown in worlds that do not bring their own light.
- **Pizza Town**: choose the toppings of its pizza signs under **Worlds** > **Signs** > **Toppings**, for one sign or all of them.
- A world picked by hand while a listed program runs stays until another listed program takes over or this one closes.
- Colours, light, weather and lamps are in `game/config/worlds.json`. Models are in `game/assets/models/worlds`, made by `tools/build_worlds.py`.
- Photograph them with `<godot.exe> --path game -- --world-sheet=C:\temp\worlds` (add `--effects` for the transitions).

## Chat commands for the streamer

They work for the Twitch account that is signed in, and for TooManyHooks, who made the app. Both can be switched off under **Redeems** > **Commands**. Nobody else can use them.

| Command | What it does |
|---|---|
| `!give @name hat beanie` | Unlocks it for good and puts it on. Without a name it is for you, and `!hat beanie` is the short form |
| `!equip @name look skeleton` | Puts it on without unlocking. Gone when something else takes its place or the app closes |
| `!set @name size 100%`, `!size 80%` | Size (70 to 140%), `height` (80 to 120%) or `color` |
| `!scene top down` | Moves the camera to a scene |

Types: `hat`, `glasses`, `neck`, `back`, `name` (nameplate), `look`, `size`, `height`, `color`. `none` takes something off. A `/` works as well, but Twitch keeps most messages that begin with one to itself.

## Blocked words

**Events** > **Bubbles** has a field for your own words and a list of slurs in a text file, `%APPDATA%\OstrichFarm\blocked-words.txt`. **Open the list** opens it, and it counts as soon as it is saved. Twitch does not publish the list behind its own filter, so this is not a copy of it.

## Nameplates

Shown automatically: what the viewer chose, else Broadcaster, else Moderator, else VIP, else their latest raid, else first-time, else a plain name.

- **Show names** on the Dashboard goes from only the ostrich on the fence to everybody, also through walls and in a crowd.
- Two can be unlocked with channel points: Neon Nights and Royal Gold.
- Raids take the ten raid designs in turn. Everyone from one raid gets the same one, with the raiding channel's name.
- Try it: **Developer tools** > **Simulated raid**.
- **Events** > **Arrivals** > **Give out raid plates automatically** switches them off.
- Switches are on **Dashboard** > **Nameplates**. Designs, names, colours and prices are in `game/config/nameplates.json` and `game/assets/nameplates` (640x192 PNG).
- Photograph them all with `<godot.exe> --path game -- --nameplate-sheet=C:\temp\plates.png`

## Cosmetics and editing a chatter

- **Ostriches** page: find any chatter, in the farm or not, and change colours, size, cosmetics, personality and statistics.
- **Redeems** page: the rewards, the look of all ostriches, a tester, and recent redemptions. One ostrich can have its own look under **Ostriches** > **Cosmetics**.
- **Build a look** on the Redeems page puts together a look, five colors, a size and a height and sells it as a reward. **New color for my ostrich** and **New size for my ostrich** let the viewer type it; they are switched off at first. Typing "normal" brings back what the ostrich was born with.
- Items, rewards and costs are in `game/config/cosmetics.json`. New item: add a `.glb` bound to the ostrich skeleton in `game/assets/models/cosmetics` and one line in that file.
- Every item can be photographed with `<godot.exe> --path game -- --cosmetic-sheet=C:\temp\items`

## Looks and filters

**Redeems** > **Looks**: Normal, Voxel, Wire frame, Skeleton, X-ray, Cartoon, Hologram, Gold statue, Balloon animal, Folded paper, or a mix in which every chatter keeps one look. Colors, cosmetics and names stay.

The **Graphics** page, under Setup, has three parts.

- **Filter:** 18 filters for the whole picture, with a strength. Speech bubbles stay sharp; names are part of the picture.
- **Picture:** brightness, contrast, color, warmth, dark corners, grain, sharpening, color fringes, depth blur, glow, fog, soft shadows, weather.
- **Performance:** ready-made levels, resolution, shadows, edge smoothing, grass, decisions per minute, and measurements.

## Timing and load

**Developer tools** > **Timing and load** shows processor, RAM, frame times and graphics card (now, average, peak), how long the start took, and how long each world needed until it was ready. **Record** writes a line every few seconds to a file for Excel. **Copy report** makes a short text for a message.

## Bottom overlay

A transparent picture of its own for the lower edge of a stream. The same ostriches, seen straight from the front, on a field that is always as wide as the picture: the smaller they are, the more room they have to run. Nothing here changes the farm, and both can be on stream at once.

**Overlays** > **Bottom overlay** sets the sizes of the ostriches, the one on the fence, the fence, the names, the speech bubbles and the messages on the fence, each for itself, with a small live picture above. Use it in OBS as the browser source below, or show it in the broadcast window instead of the farm with the switch on the same page.

## OBS

Everything can be added in two ways, all under **Twitch and OBS**.

**Browser sources.** Add a Browser source, paste the address and enter the size shown there. All three can be used at once.

| Address | Shows |
|---|---|
| `http://localhost:47820/farm` | The farm with the chosen camera |
| `http://localhost:47820/bottom` | The bottom overlay, always transparent, with a world of its own |
| `http://localhost:47820/overlays` | The alerts, with sound |

They keep running while Ostrich Farm is minimized or in the tray. Nothing is drawn for a source nobody uses. Farm and bottom overlay cost more work than capturing a window, because every frame is packed and unpacked. Frame rate, resolution and sharpness can be set.

**Windows.** The broadcast window takes the least work.

- Normal picture: add a **Window Capture** source, choose "Ostrich Farm Broadcast", and set Window Match Priority to "Window title must match". Do not minimise that window.
- Transparent picture: add a **Game Capture** source, set Mode to "Capture specific window", choose "Ostrich Farm Broadcast" and switch on **Allow Transparency**. If it stays black, set "Behind a transparent picture" to green, use Window Capture, and add a Color Key filter in OBS.
- Overlays: **Show overlay window**, then capture "Ostrich Farm Overlays". Choose a green background and add a Color Key filter. The window uses Microsoft Edge, or Chrome if Edge is missing. If OBS also has the browser source, only OBS plays the sound.

## Camera (in the live preview)

| Input | Action |
|---|---|
| Right-drag | Look around. Hold W A S D Q E to move, Shift for faster |
| Middle-drag | Pan |
| Alt + left-drag | Orbit |
| Wheel | Move closer or away |
| Left click | Select an ostrich |

## Where things are

| Path | Contents |
|---|---|
| `core/` | The simulation. Plain C#, no Godot. |
| `game/` | The Godot project: rendering, windows, assets |
| `game/config/` | Behaviors, palettes, props, scenes, default settings. Edit and restart. |
| `tests/` | Automated tests |
| `tools/build_assets.py`, `tools/build_cosmetics.py`, `tools/build_nameplates.py` | Generate every model and nameplate |
| `docs/` | Design and phase report |
| `%APPDATA%\OstrichFarm` | Your database, backups and logs |

## Testing

    dotnet run --project tests
    <godot.exe> --path game -- --smoke-test=C:\temp\farm --database=C:\temp\farm\test.db
    <godot.exe> --path game -- --pose-sheet=C:\temp\poses

The smoke test drives the real app, writes `report.txt` and screenshots, and exits with 0 if everything passed. Run it twice with the same database to check persistence. Always pass `--database` so that it does not use your real one.
