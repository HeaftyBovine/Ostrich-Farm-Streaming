# Progress report

## Update: version 1.1.0, 2 January 2027

| Requested | Status |
| --- | --- |
| Bottom overlay with its own render | Implemented, with its own world and movement. The farm is not affected any more |
| Overlay 1920 wide, all of it to run on, also with micro ostriches | Implemented, 15% to 300%. At 15% the field is almost seven times as wide as the farm |
| Own sizes for text, fence, bubbles and the rest | Implemented: six sliders and four switches, with a small live picture |
| Card in an empty farm: close button, goes with the first ostrich, version, update check, live status, change notes | Implemented |
| Words that Twitch bans, in a file | Implemented as a list of slurs in an editable text file. **Not Twitch's own list**, which is not public |
| Alignment lines in the overlay editor | Implemented: three across, three down, faint, can be switched off. Parts catch on them |
| Chat commands for the signed-in account and TooManyHooks | Implemented: give, equip, set, scene and short forms. **Limit:** Twitch shows "Unrecognized command" for most messages with a slash, so `!` works too |

Checks: 333 automated tests and 107 checks of the acceptance run pass, and two runs with 1000 random actions each. The second field costs 0.22 ms per picture with 62 ostriches, without drawing. Overlay, card, editor and pages were checked in pictures.

Not tried yet: the commands and the overlay in a real stream, and what drawing a second world costs on a real graphics card.

## Update: version 1.0.0, 1 January 2027

The first public version.

| Requested | Status |
| --- | --- |
| Optimize | Done and measured, see below |
| Check systems and fringe cases | Done: a test that does thousands of random things with broken names, wild settings and sudden closings, and an endurance test. Six bugs found and fixed |
| Glow up the control window | Implemented: settings in panels, a line under each page title, status in capsules, a marked menu entry, a short fade between pages |
| Color variations to choose from | Implemented: eight themes and three ways to choose the accent color, under App and storage, Colors |
| Welcome page with animation but without the simulation | Implemented: pictures in layers, with six ostriches on simple routes, clouds and the windmill between them. At rest while another window is in front |

| Measured, work for the processor | rc.4 | 1.0.0 |
| --- | --- | --- |
| Moving 50 ostriches, per picture | 0.28 ms | 0.10 ms |
| Moving 150 ostriches, per picture | 1.63 ms | 0.42 ms |
| Everything, 50 ostriches | 1.01 ms | 0.71 ms |
| Everything, 150 ostriches | 3.36 ms | 1.72 ms |
| Memory thrown away per picture, 150 ostriches | 125 KB | 10.5 KB |
| Opening the control window | 0.72 s | 0.16 s |

Measured on the test computer without drawing. The load on a graphics card is not part of this.

Bugs found: settings under Events, Social forgotten after a restart; two ostriches for one viewer who had waited in line; an ostrich lost when picked up with the preview hidden; a broken character in a name closing the app; one damaged setting keeping all others from being read; closing the farm while its walking area was being made.

Checks: 321 automated tests and 103 checks of the acceptance run pass. They include every theme with five accent colors, and every page in every theme. 72 changes of world and 24 openings of the farm in a row left memory where it was.

Not tried yet: OBS itself, sounds in OBS, a whole stream from start to end, and an update from inside the app. The rc.4 log from the streaming PC shows a start without errors and a connection to Twitch.

## Update: version 1.0.0-rc.4, 1 January 2027

| Requested | Status |
| --- | --- |
| Ostriches say everything in chat, or only messages to the streamer | Implemented under Events, Bubbles. The limits that already existed still apply: 120 characters, 8 bubbles at once, 8 seconds, all three adjustable. Commands with ! are not shown |
| Chatty ostriches come to the fence, without a menu entry | Implemented: three messages in 20 seconds, adjustable. Six at a time at most, so that a raid does not fill the fence |
| An @ brings two ostriches together | Implemented |
| Friendships that grow with talking | Implemented with five levels, kept in the database. Measured over hours of farm life, two ostriches are within 4 m of each other for 12% of the time as strangers and 49% at the highest level |
| Emotes in speech bubbles | Implemented for Twitch and channel emotes. Partial: animated ones stand still, and emotes of browser extensions stay words, because Twitch sends them as plain text |
| Chat history on the fence | Implemented. Above the head while there is room, otherwise beside the ostrich |
| Find Ostrich with suggestions | Implemented at the lower left of the control window |
| Sent to the fence without a timer | Implemented. Makes way when somebody else is waiting or when a reward needs the ostrich |
| Pick up the selected ostrich | Implemented |
| Free glows while something does not end by itself | Implemented on the Ostriches page and in the bar below the preview |
| Names hidden behind something: on or off | Implemented on the Dashboard |
| Ostriches do not run through each other | Implemented: paths bend around others, bodies are solid, aggressive ones shove. Exceptions: the crowd at the gate and the sleepers in the barn |
| Larger range for the vehicle, hills, no falling off | Implemented. In the pirate world it stays on the island |
| Silly speed and bump values | Implemented: 540 km/h and 5000% |
| "Until the stream ends" is called "First Stays" | Renamed |

Checks: 315 automated tests and 102 checks of the acceptance run pass. A parked vehicle needs 0.01 microseconds per picture.

Not tried yet: real emote pictures from Twitch (the test computer cannot reach them, a stand-in was used), a real graphics card on Windows, OBS, a real Twitch channel.

## Update: version 1.0.0-rc.3, 31 December 2026

The first crash on the streaming PC: version rc.2 closed at "Setting up the controls". Repeated here with the settings from that PC. The layout of the control window went round in circles when the saved height of the preview did not fit, until the engine's queue was full. It is now worked out from what the parts need, once per picture at most. The acceptance run tries twelve combinations of window size and saved layout. The log is written at once, because all logs of the crash were empty.

## Update: version 1.0.0-rc.2, 31 December 2026

A test version, not 1.0 yet. The number goes on from 1.0.0-rc.1 so that the installed app can update to it.

| Requested | Status |
| --- | --- |
| Broadcast and overlay window do not open by themselves | Implemented under App and storage: only if open last time (standard), always, never |
| Both buttons in the same color and smaller | Implemented |
| Clicking an ostrich does not leave a page that needs it | Implemented for event tests, test viewers, reward tests, bans and the look builder. A double click always opens Ostriches |
| Resizing breaks content | Reproduced and fixed. The middle column pushed the lower end of all three out of the window. The smallest window is now 1080 x 480 |
| Event tests under Developer tools | Moved |
| Events in Activity | Implemented as a kind of its own: follows, bits, subs, gifts, alerts, turns on the fence, start and end of the stream |
| Hide the farm preview | Implemented. If nothing else shows the farm, it is not drawn at all |
| Default world or last used | Implemented on the Worlds page |
| No automatic raid plates | Implemented. Plates from earlier raids are then not shown by themselves either |
| "Stays" only in the single overlay | Done |
| Redeemable looks, colors, size, height | Implemented: a builder, and rewards where the viewer types a color or size, random ones, or a step bigger, smaller, taller, shorter |
| Stop measuring time and load | Implemented |
| Unique sound on arrival | Implemented: one for all, a melody for each chatter, or a chosen one for a single ostrich |
| Show arrivals with or without a plate, always | Implemented, also as one switch |
| Fence waits for arrivals, or ignores them | Implemented. It waits for a minute per turn at most |
| Own channel point redeems | Implemented under Overlays: typed or chosen from the Twitch list, counted, with an alert each |

Checks: 286 automated tests and 93 checks of the acceptance run pass. The real app was used with a mouse, a stand-in for Twitch and Chrome: start without extra windows, sounds and an own redeem on the overlay page, clicks and double clicks on an ostrich, the smallest window, and a restart with the broadcast window open.

Also fixed: after the overlay editor had been opened once, every change of world took 10 to 20 times as long.

Not tried yet: a real graphics card on Windows, OBS, a real Twitch channel, the sounds in OBS.

## Update: version 1.0.0-rc.1, 31 December 2026

| Requested | Status |
| --- | --- |
| Move the parts of the Dashboard | Implemented: drag the six dots, or use the arrow keys. Remembered. "Original order" brings the first one back |
| Raids under Events, Nameplates on the Dashboard | Moved. Raids are in the part Arrivals. "Names and raids" is gone |
| Scene is Worlds, Points and cosmetics is Redeems, Shows and arrivals is Events | Renamed |
| Reports and suggestions to the developer | Implemented with a Google form. The app fills it in and opens it; the person presses Submit. Technical details are shown before, without names or accounts |
| Update log from the Welcome page | Implemented, readable without the internet, with a link to GitHub |
| Range of the names | From only the ostrich on the fence to everybody, also through walls and in a crowd. It adapts to every camera |
| Better name for the capsule behind the alert, more containers | Backdrop. New: card, framed board, ticket |
| Git repository | https://github.com/HeaftyBovine/Ostrich-Farm-Streaming |
| Version check and updates in the app | Implemented through GitHub releases. Asks before downloading and again before installing. Size and SHA-256 must be right |
| Prepare 1.0 | Release export with .NET included, installer, portable .zip, licenses, automatic tests and builds on GitHub, instructions in RELEASING.md |
| Colorful icon | Implemented: program, installer, windows and tray |

Checks: 264 automated tests pass. The acceptance run passes 81 checks, both from the source and in an exported program without Godot or .NET beside it (Linux). Dragging and the report button were used with a real mouse. The new shapes were checked in Chrome.

Fixed: the backdrop was missing in the editor's preview.

Limits: the installer is not signed. Building the .exe needs a package source that is not reachable from the test computer, so GitHub builds it.

## Update: version 0.11.0, 31 December 2026

| Requested | Status |
| --- | --- |
| An ostrich says only what its chatter wrote | Implemented for fence bubbles, the talking ostrich and all tests. Now a rule in the design |
| "Send to Fence" | Renamed |
| Capsules that hold the overlay's contents | Implemented: speech bubble, cloud, wooden sign, ribbon, comic burst, and own pictures (PNG, SVG and others). For each text, or one behind everything. They grow with the text |
| Picture, sound and video in the editor, with radio buttons | Implemented, moved out of the page |
| Editor button for every alert | Implemented |
| Selectable durations | Implemented in the list and in the editor: 3 seconds to 2 minutes, or as long as sound and video |
| Text formatting | Implemented: bold, italic, underline, raised, lowered, font, size, color for marked letters; alignment for the whole text |
| "Editor" instead of "Arrange" | Renamed |
| Delete own alerts, never the included ones | Implemented, with a question first |
| Look of ostriches under Channel points and cosmetics | Moved. Also new: a look for a single ostrich |
| Bottom overlay under Overlays | Moved |
| "Set up in OBS" accented | Implemented |
| Population on the Dashboard | Moved. The rest of that page is now "Names and raids" |
| World changes for channel points | Implemented: typed, random or a certain world, with a rest time. "New look for my ostrich" is an extra, switched off |
| "Scenes" instead of "Camera" | Renamed. "Scene" with the worlds is right above it |
| Own account first among accounts without an ostrich | Implemented, added once after signing in |
| Order of Setup | Twitch and OBS, Graphics, App and storage, Developer tools |
| Welcome page without "Check every", and better looking | Implemented. The setting is under Twitch and OBS, Live check |
| Broadcaster plate | Implemented with its own drawing in the style of the badge. Arrives with the gate camera like every plated ostrich. Because the own account is on the list above, it has to be taken out first |

Checks: 255 automated tests pass. Headless acceptance run: 78 checks on a new database, no failure. With a real mouse and keyboard and a stand-in for Twitch: sign-in, opening, own account on the list, Broadcaster plate from chat, typing and formatting in the editor, capsules. Capsules, formatting and pictures were compared in Chrome with the editor.

Limits: the rewards are created on Twitch only after "Keep these rewards on my channel" is switched on. Windows, OBS and the real Twitch remain untested.

## Update: version 0.10.0, 31 December 2026

| Requested | Status |
| --- | --- |
| Light welcome screen with "Open the Farm" | Implemented. Everything else is loaded only then, and unloaded again when the farm closes |
| Live sign, check every 1 to 10 minutes, refresh button | Implemented on the welcome screen, in the control window and on the Dashboard |
| Not live: clear the farm and return to the welcome screen | Implemented. An end is checked a second time after 20 seconds, and a failed check never counts as an end. A farm opened without being live stays open for setting up |
| Only this stream's viewers | Implemented. If the app is restarted during the same stream, those who were there come back |
| Reset session button | Implemented on the Dashboard |
| Climb the barn | Implemented for all 28 worlds. Stays until somebody else climbs, for a time, or until the stream ends |
| Dance and Run as rewards that go on | Implemented |
| Fence Time with the viewer's own text | Implemented |
| Chat bubbles in the background and on the fence, for a time or until the next message | Implemented. Messages deleted by moderators disappear |
| `!lurk` in the barn, Put to bed button | Implemented. 17 places in the barn, 8 on the grass in front of it, then nearby |
| To bed after inactivity, sleepers first when the farm is full | Implemented |
| Timeouts bring the UFO by themselves | Implemented, and on for everybody. The ostrich may return when the timeout ends |
| Everything works with Twitch | A list shows for each of twelve kinds of event whether Twitch sends it. A test sends each kind through the app in Twitch's own form. Rewards made on Twitch itself now also trigger alerts. **Not run against the real Twitch** |

Checks: 243 automated tests pass. Headless acceptance run: 73 checks on a new database, no failure, among them closing and opening the farm three times without anything left behind. With a stand-in for Twitch and a real mouse: signing in on the welcome screen, live sign, opening, chat, `!Lurk`, Fence Time, a timeout, and the return to the welcome screen after the stream ended.

Fixed: when a waiting viewer got a place, a second ostrich was sometimes sent home for nothing. Redeeming an action before the first chat message was refunded instead of done.

Limits: after closing the farm, the program keeps about as much memory as before, and uses it again at the next opening. Bubbles without room above their ostrich are left out.

## Update: version 0.9.2, 31 December 2026

Added the world **Zoo**: a safari lodge with an aquarium, giraffes, elephants, flamingos, penguins, a lion and zebras behind the back fence with signs at their enclosures, a Ferris wheel, an elephant gate, a zebra jeep, play balls, climbing rocks with a waterfall, butterflies, and a transition of growing zebra stripes. It has no light of its own, so the time of day can be changed. 28 worlds now. The animals are part of the scenery and do not move.

Checks: 186 automated tests and the headless acceptance run (52 checks) pass. Checked in pictures, including driving the jeep.

## Update: version 0.9.1, 30 December 2026

| Requested | Status |
| --- | --- |
| A Papa Johns world | Not built as that brand. Added instead: **Pizza Town**, an original pizza world with its own models, light, falling cheese, signs, delivery van and transition. 27 worlds now |
| Entrance sign shaped like a pizza | Implemented, for the gate and the small farm sign |
| Pineapple as standard, toppings can be changed | Implemented: ten toppings, for each of four pizzas or all at once, with an amount. Standard is pineapple and ham |
| Barn sign in the shape of the brand's logo | Not built. The barn has a wooden pizza peel as its sign |
| Timed debug information | Implemented: start in steps, every world change (files, building, first pictures, with transition), processor, RAM, frame times, graphics card, memory. Curves, average and peak, recording to a CSV file, a report to copy, and a run through all worlds |

Checks: 186 automated tests pass. Headless acceptance run: 52 checks on a new database, no failure. Signs, toppings and the timing page were checked in pictures.

Limits: the graphics card value depends on the driver. "Measure every world" shows the worlds on stream while it runs.

## Update: version 0.9.0, 30 December 2026

| Requested | Status |
| --- | --- |
| Way to every external folder | Implemented: database, backups, log, own fonts, files used by alerts, linked games |
| Browser sources besides window capture | Implemented for the farm, the bottom overlay and the overlays, all usable at once. Checked in Chrome. **OBS itself is untested** |
| Keep going while minimized | Implemented and checked with all windows minimized (Linux) |
| Close to system tray | Implemented for Windows. **Untested: there is no Windows here** |
| Picture and sound of an alert from a file or link | Implemented and checked in Chrome |
| Clearer which alert is being changed | Implemented: list first, then one alert with its name always in sight and a switcher. The layout window has the same switcher |
| Blocked words hidden | Implemented: dots until the field is clicked |
| Names and order of pages | Events is now Shows and arrivals. Alerts is Overlays. Worlds, Scene, Text and fonts are Scene. Programs is Game Link. Broadcast and Twitch are Twitch and OBS. Settings of Ostriches is Crowd and names. Performance is part of Graphics. Storage is App and storage |
| Light only where it can change | Implemented |
| Resizable panels, movable activity columns, foldable navigation, search at the bottom | Implemented and used with a real mouse. Remembered after a restart |

Checks: 185 automated tests pass. Headless acceptance run: 51 checks on a new database, 49 after a restart, no failure. Chrome received farm and bottom overlay at the same time, also with every window minimized and also without WebGL, and showed alerts with a local picture, a web picture and a web sound. Resizing, moving columns, folding, searching, blocked words and choosing an alert were done with a real mouse.

Limits: farm and bottom overlay as browser sources cost more than capturing a window. Frame rate at full size was not measurable here, because the test computer has no graphics card.

## Update: version 0.8.0, 30 December 2026

| Requested | Status |
| --- | --- |
| Sound for an event | Implemented for nine kinds of event. Nine sounds included, own files possible |
| Link to a YouTube video | Implemented, also direct links and files. **Tested only with a stand-in: YouTube cannot be reached from the test computer** |
| Video off, only sound | Implemented. YouTube's own rules ask for a visible player; the page says so |
| Text and details, editable layout | Implemented with a layout editor |
| Separate window for it | Implemented with Edge or Chrome. Tested with Chrome on Linux. **Edge on Windows is untested** |
| Ostrich as a talking head | Implemented |

Also new: follows, bits, sub tier, streak and anonymous gifts from Twitch.

Checks: 183 automated tests pass. Headless acceptance run: 47 checks on a new database, 45 after a restart, no failure. A real browser showed six alerts with sound, video and talking ostrich. Opening the window, playing an alert, dragging a part and closing were done with a real mouse.

Limits: Twitch clips and other video sites are not supported, only YouTube and direct links. Fonts installed in Windows work in the window, and in OBS on the same computer.

## Update: version 0.7.0, 30 December 2026

| Requested | Status |
| --- | --- |
| Secret vehicle menu | Implemented. Opens by clicking the vehicle, closes when another page opens, absent from menu, search and activity filters |
| Camera for a bottom overlay with transparency | Implemented. Transparency is correct in the rendered image. **Capture in OBS on Windows is untested**; a green background is available as a fallback |
| Twirl on the fence | Implemented, with a switch and an adjustable pause |
| More graphics settings and filters | Implemented: 18 filters, 14 picture settings, extra smoothing |
| Ostrich looks | Implemented: voxel, wire frame, skeleton, X-ray, cartoon, hologram, gold, balloon, paper, and a mix |

Checks: 168 automated tests pass. Headless acceptance run: 45 checks on a new database, 43 after a restart, no failure. All looks, filters and effects, the overlay's transparency and the twirl were checked in pictures. The menu, looks and overlay button were used with a real mouse.

Fixed: feathers of the original model were inside out and lit from the wrong side; half-transparent parts of a transparent picture were too bright.

Limits: large blocks make names hard to read. Depth blur softens names in front of distant scenery. The voxel look draws more triangles than the normal one.

## Update: version 0.6.0, 30 December 2026

| Requested | Status |
| --- | --- |
| Bring in: front of the line and onto the fence | Implemented. Whoever is up there finishes first |
| A chosen behavior stays until Free or inactivity | Implemented. A fence show may interrupt it, then it continues |
| Edit, add and remove channel point rewards | Implemented, with six kinds of reward |
| Activity filters and columns | Implemented, up to six columns |
| Decisions per minute | Implemented. Old settings are converted |
| Font choice for names, bubbles and signs | Implemented: 17 fonts included, Windows fonts, own files |
| Editable text in the world | Implemented: click to select. Invented lettering on background buildings stays decoration |
| Drivable vehicle | Implemented in all worlds. Genre worlds have their own vehicle and marks, holidays use the tractor |
| UFO for banned chatters | Implemented. Timeouts optional |
| Credit | "Made by TooManyHooks" in the control window, on the gate sign, and in the README |
| Twitch sign-in and live events | Implemented against Twitch's documentation and a stand-in server. **Not yet run against the real Twitch** |
| Sword on the Moderator plate | Implemented |
| Camera shortcuts | Implemented. The part that works behind a game is **untested on Windows** |

Checks: 156 automated tests pass, among them real HTTP and WebSocket connections to a stand-in for Twitch. Headless acceptance run: 42 checks on a new database, no failure. Selecting the vehicle, driving, selecting a sign, adding a column, and recording and using a shortcut were done with a real mouse and keyboard.

Fixed: any change of a setting restored a minimised broadcast window and gave it the keyboard.

Limits: sound effects are not included. The app cannot write in chat. Restoring default settings keeps rewards, signs, columns, shortcuts and the Twitch setup.


## Update: version 0.5.0, 30 December 2026

| Requested | Status |
| --- | --- |
| World themes: Western, Horror, Sci-Fi, Cyberpunk, Magic | Implemented |
| A few other popular genres | Implemented: Medieval Kingdom, Post-Apocalypse, Pirate Cove, Samurai Garden, Retro Arcade |
| Holidays | Implemented: New Year's Eve, Lunar New Year, Valentine's Day, Mardi Gras, St. Patrick's Day, Easter, Ramadan & Eid, Fourth of July, Halloween, Day of the Dead, Diwali, Thanksgiving, Hanukkah, Christmas, Kwanzaa. More can be added in `worlds.json` |
| Tie an .exe to a world | Implemented. Logic tested here; reading Windows programs still has to be tried on Windows |
| A unique transition per world | Implemented, 26 effects |
| Fade everyone else during a fence show | Implemented, 55% by default, adjustable |
| New control window | Implemented: world-coloured theme, picture gallery, setting search, foldable sections, camera buttons, fence status, coloured activity list, first-start help |

Checks: 111 automated tests pass. Headless acceptance run: 32 checks on a new database and 30 after a restart, no failure. All worlds, all transitions and every control page were checked in pictures. A world is exchanged in 17 to 57 ms, hidden by the transition.

Limits: holidays keep the farm's buildings and add decorations and one large centrepiece. Worlds change the look, not the layout. The models are generated and can be replaced one file at a time. There is no automatic holiday calendar and no sound. Restoring default settings keeps the program list and blocked words.

## Update: version 0.4.0, 30 December 2026

**Added**
- Subscriptions, resubs and gifts: the ostrich jumps on the front fence, shows the message in a speech bubble and jumps back. 30 seconds, adjustable. One at a time, others wait in line.
- Automatic camera: Gate for arrivals with a nameplate, Foreground for fence shows, then back to the streamer's own view. Arrivals are skipped while anyone is on the fence or in line.
- Events page with settings, tests and the current queue.
- The Foreground preset was moved back so that ostriches on the fence fit with their bubbles.

This covers acceptance criteria 14 and 15 with simulated events. Live events arrive with Twitch in Phase 2.

**Tested:** 103 automated tests pass, including ten subscriptions at once, and all 28 checks of the graphical run.


## Update: version 0.3.0, 30 December 2026

**Added**
- 15 nameplates: 2 redeemable, 10 raid, moderator, VIP, first-time.
- Raid tracking, with a simulated raid in Developer tools. Live raids, badges and redemptions arrive with Twitch in Phase 2.
- `!plate NAME` and `!plate auto`; a nameplate choice for every chatter on the Ostriches page.

**Tested:** 86 automated tests pass, and all 21 checks of the graphical run, plus a restart on the same data.

**Known limit:** who came with a raid is an estimate, because Twitch does not say. The rules are in DESIGN.md, section 7.


## Update: version 0.2.0, 30 December 2026

**Added**
- 52 cosmetics: 17 hats, 10 glasses, 12 neck items, 13 back items. No ostrich has any until its viewer unlocks one.
- Channel point rewards with permanent unlocks, refund decisions and a tester. **The connection to Twitch itself is Phase 2.**
- Chat commands `!wear` and `!takeoff`, tested with simulated chat.
- Editor for every chatter, in the farm or not: colours, size, cosmetics, personality, needs, statistics.

**Tested:** 67 automated tests pass. All 18 checks of the graphical run pass. Every item was inspected standing, and a sample of each kind while eating, running, dancing and sleeping. A chatter who was not in the farm was edited with a real mouse and the change was saved. Phase 1 databases are upgraded after a backup.

**Cost of a fully dressed flock of 50:** about 395 draw calls instead of 287.

**Known limits:** cloth does not swing. Feathers can poke through the cape for a moment during wild dances. Still untested on Windows and with OBS.

---

Version 0.1.0, 29 December 2026.

**All ten Phase 1 items are implemented.** Tested on Linux with a software renderer. **Not yet run on Windows, on a real graphics card, or with OBS.**

## Phase 1 checklist

| Item | State | Notes |
|---|---|---|
| Project architecture | Done | Simulation separate from Godot, event bus, data-driven configuration |
| Default farm | Done | Barn, fences, gate, troughs, hay, tractor, windmill, trees. Models are **temporary assets** |
| Animated ostrich model | Done | 22 bones, 17 animations plus walk to sprint, 3 dances. **Temporary asset** |
| Spawning | Done | Through the gate, with population limit and waiting line |
| Autonomous movement | Done | Acceleration, turning, separation, stuck recovery |
| Navigation | Done | Baked at runtime from object footprints |
| Basic behaviors | Done | 24 happen on their own; lurk and leave on request |
| Adjustable camera | Done | Mouse, keyboard, numbers, presets, lock, orthographic |
| Two windows | Done | One render shared by both |
| Simulated viewers | Done | Developer tools page |

**Brought forward from later phases:** saved profiles, settings and camera views; backups and damage recovery; needs and personality; basic statistics; nameplates; manual time of day.

## Behaviors from the specification

- **Working:** idle, walk, run, sprint, rest, sleep, eat, drink, peck, forage, investigate, stretch, preen, dust bathe, dance, chase, flee, follow, socialize, observe the streamer, approach the camera, seek shelter.
- **Partial:** *kick* plays the animation at crates, barrels and bales but moves and damages nothing until Phase 4. *Seek shelter* reacts to night, not rain or snow.
- **Planned:** attacking objects and escaping (Phase 4). Personality drift (Phase 5).

## Acceptance criteria (section 31, whole first release)

| # | Criterion | Result |
|---|---|---|
| 1 | Launches | Pass on Linux. **Windows untested** |
| 2 | 3D farm rendered | Pass |
| 3 | 50 simulated ostriches | Pass |
| 4 | Autonomous navigation and behavior | Pass: three 20-minute runs with 50 birds, no teleports |
| 5 | Persistent realistic palettes | Pass |
| 6 | No duplicate ostriches | Pass |
| 7 | Camera moves and rotates | Pass, with real mouse and keyboard input |
| 8 | Camera settings saved and restored | Pass |
| 9 | Webcam on a movable object | Not started, Phase 3 |
| 10 | Webcam moves independently of the camera | Not started, Phase 3 |
| 11 | Separate administration window | Pass |
| 12 | Twitch chatters spawn ostriches | Built, passes with a stand-in for Twitch. **Real channel untested** |
| 13 | "lurk" makes the ostrich lie down | Pass with simulated chat |
| 14 | Subscription sequence | Pass with simulated events. Real channel untested |
| 15 | Simultaneous subscriptions | Pass with simulated events. Real channel untested |
| 16 | Objects can be destroyed | Phase 4 |
| 17 | Destruction persists | Phase 4 |
| 18 | Settings and diagnostics | Partial: every page shown works; pages for later phases are absent |
| 19 | Simulated Twitch events | Partial: chat, roles, raids, subscriptions, redemptions |
| 20 | OBS can capture the window | **Untested.** It is a normal window with a fixed title |
| 21 | Survives integration failures | Partial: database damage, missing models and failing handlers. Other integrations do not exist yet |

## Measurements

50 ostriches, 1280x720, medium settings, 2 processor cores, software rendering.

| Measure | Result | Target |
|---|---|---|
| Simulation per frame, including path searches | 0.2 to 0.7 ms | 0.5 ms |
| Simulation without Godot, 50 / 200 ostriches | 0.02 / 0.09 ms | |
| Animation per frame | 0.2 to 0.6 ms | 1.5 ms |
| Draw calls | about 290 | 500 |
| Triangles, shadows included | about 1.3 million | |
| Memory | about 130 MB, plus 111 MB graphics | 500 MB |

Frame rate here (2 fps) says nothing about a real graphics card. The higher simulation times come from frames that are half a second apart.

## Tests

- 48 automated tests, all passing: configuration, events, viewers, behavior, simulation, persistence.
- End-to-end run of the real app: all 15 checks passing with rendering, or 16 when the database already has viewers.
- A clean copy was built and started from nothing.

## Problems found and fixed

- The navigation map sometimes stayed empty after start (Godot 4.8 asynchronous sync). Then 8 of 8 starts succeeded.
- About ten visible teleports in 20 minutes when birds jammed in crowds. Now none.
- Names overlapped in crowds. The nearest one wins now, and size on screen is limited.

## Known limitations

- `Start Ostrich Farm.bat`, for the source code, was written without a Windows machine to test on.
- Transparency is correct in the rendered image; whether the window and OBS keep it depends on driver and capture method.
- The farm starts empty until somebody chats. Developer tools can add test viewers.
- Birds can briefly overlap in dense crowds.
- Time of day resets at restart.

## Next

1. A whole stream with 1.0.0: OBS, sounds, frame rate.
2. Signing the installer, so that Windows does not warn about it.
3. A shared chat command registry with cooldowns and permissions.
4. Phase 3: webcam in the scene, audio, OBS control.
