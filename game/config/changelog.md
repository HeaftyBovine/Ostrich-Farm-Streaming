# Update log

## 1.1.0, 2 January 2027

### New
- The bottom overlay is a picture of its own. The ostriches use the whole width at every size, and very small ones have a huge field to run on. Nothing in it changes the farm any more.
- Sizes for everything in the bottom overlay: ostriches, the one on the fence, fence, names, bubbles and messages on the fence. With a small preview, under Overlays.
- Chat commands for you: give or lend cosmetics, nameplates and looks, set size, height and color, and move the camera. For example "!give @name hat beanie" or "!scene top down". All of them are under Redeems, Commands.
- A list of slurs that are replaced with stars, as a text file you can open and change. Your own quick list stays. See Events, Bubbles.
- Thin lines in the overlay editor help to align parts. They are never part of the alert.
- The card in an empty farm shows the version, looks for updates, shows whether you are live, and opens the change notes.

### Changed
- The card in an empty farm can be closed, and goes by itself when the first ostrich arrives.
- "Bottom overlay" is no longer a camera. To see it in the broadcast window, switch it on under Overlays, Bottom overlay.

### Fixed
- The update log was hard to read with the theme Daylight.

## 1.0.0, 1 January 2027

The first public version of Ostrich Farm.

### New
- Eight color themes for the app: Charcoal, Midnight, Barn red, Meadow, Savanna, Dusk, Daylight and High contrast. See App and storage, Colors. The highlight color can follow the world, belong to the theme, or be your own.
- The Welcome page is alive: ostriches stroll past the barn, one balances on the fence, clouds drift and the windmill turns. Click the one on the fence.
- "Small movements" under Colors switches off this animation and the fades in the app.

### Changed
- The farm takes much less work, above all with many ostriches. With 150 of them, moving everybody takes about a quarter of the time it did.
- The app opens the farm faster.
- The pages of the app are tidier: settings that belong together share a panel, and each page says what it is for.

### Fixed
- The settings under Events, Social were forgotten when the app was closed.
- A viewer who waited in line for a place could end up with two ostriches.
- Picking up an ostrich while the farm preview was hidden could make it disappear.
- A name with broken characters could close the app.
- Damaged or incomplete settings no longer keep the app from starting. What cannot be read goes back to its default.
- Closing the farm at the moment its world was still being prepared could close the app.

## 1.0.0-rc.4, 1 January 2027

Still a test version on the way to 1.0. This version adds to your farm's database. Older versions cannot open it afterwards. A backup is made first.

### New
- Emotes are shown as pictures in speech bubbles. This works for Twitch's own emotes and those of channels.
- "Ostriches say everything in chat" can be limited to messages written to you with an @.
- Chat history on the fence: what somebody writes up there stacks up, so a conversation can be followed.
- A chatter who writes several messages in a row has an ostrich that walks up to the fence, without jumping on it.
- When a chatter mentions another with an @, their two ostriches get together.
- Friendships: the more two chatters write to each other, the more often their ostriches look for each other's company. There are five levels. See Ostriches, Friends, and Events, Social.
- Find Ostrich, at the lower left: type a few letters and choose a chatter who is in the farm.
- Hold the mouse button on the selected ostrich to pick it up and carry it.
- An ostrich you send to the fence stays until you click Free or until somebody else is waiting. Events, Fence has the old time limit.
- The Free button glows while an ostrich is kept busy by something you told it to do.
- Names can stay visible when something is in front of them. The switch is on the Dashboard, under Show names.

### Changed
- Ostriches no longer walk through each other. They walk around others, and an aggressive one sometimes shoves another aside.
- Drive out of the farm, up the hills and onto the scenery behind it. Trees fall over. At the edge of the map the vehicle bounces back.
- Top speed goes up to 540 km/h and bumps up to 5000%.
- A parked vehicle takes no work at all.

## 1.0.0-rc.3, 31 December 2026

### Fixed
- The app closed without a word at "Setting up the controls" if the farm preview had been made taller than the window has room for.
- The log is now written at once, so it also tells what happened before a crash.

## 1.0.0-rc.2, 31 December 2026

Still a test version on the way to 1.0.

### New
- Arrivals: the camera can show everybody who enters, with or without a nameplate. The time on the fence can wait for them.
- Sounds on arrival: one sound for everybody, or a melody for each chatter that is theirs alone. One ostrich can also have a sound you choose.
- Build looks for channel points: a look, five colors, size and height. Rewards can also let the viewer type a color or a size.
- Your own channel point redeems, made on Twitch, can be added under Overlays. They are counted and get their own alert.
- Activity lists follows, bits, subs, alerts and turns on the fence as events.
- The farm can always open in a world you choose.
- The farm preview can be hidden. Without preview, broadcast window and OBS, the farm is not drawn at all.
- Raid plates and the measuring of time and load can be switched off.

### Changed
- Broadcast window and overlay window only open by themselves if they were open last time. Under App and storage you can choose always or never.
- The buttons for both windows are smaller and have the same color.
- A click on an ostrich fills in its name where a page asks for one, instead of leaving that page. A double click always opens the ostrich.
- Event tests are now under Developer tools.
- How long an alert stays is no longer in the list of overlays, only in the alert itself.

### Fixed
- After the overlay editor had been opened once, every change of world froze the app for several seconds.
- In a small window the lower end of every page was cut off, whatever you scrolled.

## 1.0.0-rc.1, 31 December 2026

Release candidate: everything planned for 1.0, to be tried on a real stream first.

### New
- A real program with its own icon and an installer. Godot and .NET no longer have to be installed.
- Ostrich Farm looks for a newer version once a day and asks before it downloads anything. Every download is checked before it can be used.
- Feedback: report a problem or suggest something to the developer.
- This update log, from the Welcome page.
- The parts of the Dashboard can be dragged into another order.
- Three more shapes for overlays: card, framed board and ticket.

### Changed
- "Show names" now goes from only the ostrich on the fence to every single one, also through walls and in a crowd.
- The shape behind a whole alert is now called Backdrop.
- Scene is now Worlds, Points and cosmetics is Redeems, and Shows and arrivals is Events.
- Nameplates are on the Dashboard, and Raids are under Events, Arrivals.

### Fixed
- The editor did not show the shape behind an alert.

## 0.11.0, 31 December 2026

### New
- An overlay editor with formatted text, capsules, and pictures, sounds and videos in one place.
- Channel points can change the world, or the look of one's own ostrich.
- Broadcaster nameplate.
- A new Welcome page.

### Changed
- An ostrich only ever says what its chatter wrote.
- Your own account comes first among those that never get an ostrich.

## 0.10.0, 31 December 2026

### New
- Welcome page that shows whether you are live, and a session for every stream.
- Rewards: Climb the barn, Dance, Run and Fence Time.
- Chat bubbles, !lurk in the barn, and beds for the inactive.
- Timeouts bring the UFO.

## 0.9.0 to 0.9.2, 30 and 31 December 2026

### New
- Pizza Town and Zoo. 28 worlds in all.
- Browser sources for OBS that also work while the app is minimized.
- Close to the system tray, movable panels and columns, search.
- Measurements of loading times, processor and memory.

## 0.8.0, 30 December 2026

### New
- Alerts for follows, subs, bits, raids and more, with sound, video and a talking ostrich.

## 0.7.0, 30 December 2026

### New
- Filters, picture settings, ten looks for the ostriches, and the bottom overlay.

## 0.6.0, 30 December 2026

### New
- Live connection to Twitch, editable rewards, signs and fonts, a vehicle to drive, and a UFO for bans.

## 0.1.0 to 0.5.0, 29 and 30 December 2026

### New
- The farm, ostriches with a will of their own, 52 cosmetics, nameplates, fence shows and the first 26 worlds.
