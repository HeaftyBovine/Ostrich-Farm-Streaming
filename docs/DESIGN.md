# Ostrich Farm: design

Covers the ten pre-implementation items in section 32 of the specification. Items marked *planned* are designed but not built.

## 1. Technology evaluation

| Proposed | Decision | Reason |
|---|---|---|
| Godot 4.x | **Godot 4.8 (.NET)** | Current stable (10 December 2026). Several native windows, light renderer, no royalties. |
| C# | **C# on .NET 10** | Godot 4.8 requires .NET 10. |
| SQLite | **SQLite through Windows' own `winsqlite3.dll`** | No database package to ship or update. The binding is about 130 lines. |
| GLTF/GLB | **Yes** | All models are GLB files that open in Blender. |
| Navigation meshes | **Yes**, baked at runtime | Lets destroyed fences become real openings. |
| State machine or behavior tree | **State machine + weighted choice** | Behaviors are data. A tree would add structure this problem does not need. |
| Native physics | **Phase 4 only** | Ostriches move on the navigation mesh, which is much cheaper than 50 physics bodies. Physics is for debris and kicked objects. |
| Twitch API and EventSub | **Yes**, WebSocket transport + device code login | Works without a server or a client secret. |
| OBS WebSocket | **Yes**, protocol v5 *(planned)* | Built into OBS 28 and later. |
| Godot `CameraServer` for the webcam | **Substituted** by Windows Media Foundation *(planned)* | In Godot 4.8 `CameraServer` has no Windows implementation (the engine source contains only a stub). |
| JSON configuration | **Yes** | Validated at startup. Unknown keys are errors. |

**Renderer:** Mobile on Vulkan. It costs less than Forward+, and this app shares the GPU with a game and an encoder. Changing it is one project setting.

## 2. Risks and dependencies

| Risk | Phase | Mitigation |
|---|---|---|
| Webcam capture needs a native Media Foundation layer | 3 | Build and test it alone first. Cameras are often exclusive to one program, so OBS and Ostrich Farm may not both open the same one: support the OBS Virtual Camera as a source and document it. |
| Transparent windows depend on the graphics driver and capture method | 3 | Optional. Fallback: solid background colour with a chroma key filter in OBS. |
| GPU contention with games | all | Frame cap, render scale, quality presets, one shared render for both windows. Must be measured on the streaming PC. |
| EventSub delivers events at least once, and reconnects | 2 | Ids are deduplicated already. The adapter will implement the session handover protocol. |
| Refresh tokens for public clients can be used only once | 2 | Store the new token before using it. Encrypt with Windows DPAPI, outside the database. |
| Follows, subscriptions, bits, redemptions, bans each need a permission | 2 | Request together, show which are missing, keep working without them. |
| Asynchronous navigation sync in Godot 4.8 can leave a map empty | 1 | Seen in testing. Turned off; synchronous sync is reliable. |
| Unpredictable names and messages on stream | 2 | Text is never parsed as markup. Filtering, length limits and a block list come with speech bubbles. |

Runtime dependencies: Godot 4.8 and .NET 10. No third-party packages.

## 3. Directory structure

    core/          OstrichFarm.Core, no Godot reference allowed
      Events/        bus, event types, deduplication
      Behavior/      definitions, selection, state machine
      Simulation/    flock, movement, spatial grid, places
      Model/         profile, traits, needs, appearance
      Persistence/   SQLite, migrations, backups
      Config/        typed, validated configuration
    game/          Godot project
      config/        behaviors, palettes, props, settings, scenes/*.json
      assets/        models/*.glb, shaders
      src/World      scene building, light, navigation overlay
      src/Ostrich    poses, rig, views
      src/Systems    camera, output, navigation, settings, assets, simulator, tests
      src/Admin      control window
    tests/  tools/  docs/

## 4. Subsystems and interfaces

| Manager in the specification | Implementation | Phase |
|---|---|---|
| Simulation, Ostrich | `FarmSimulation` | 1 |
| Behavior | `BehaviorController`, `BehaviorSelector`, `behaviors.json` | 1 |
| Animation | `PoseLibrary`, `OstrichRig`, `OstrichView` | 1 |
| Navigation | `GodotNavigation` behind `INavigation`; `Locomotion` | 1 |
| Scene | `FarmScene` + `SceneConfig` | 1 (one scene) |
| Event | `EventBus`, `CelebrationDirector`, `CameraCues` | built |
| Camera | `CameraRig` | 1 |
| Persistence | `Database` behind `IProfileStore` | 1 |
| Settings, Asset, Logging | `SettingsService`, `AssetLibrary`, `GameLog` | 1 |
| Twitch | `TwitchLogin`, `TwitchConnection`, `TwitchEvents` | built |
| Channel points | `RewardBook`, `RewardActions` | built |
| Vehicle and temporary damage | `Yard` (rules), `VehicleYard` (drawing) | built |
| Alerts | `AlertBook`, `AlertDirector`, `AlertServer`, `AlertHost`, `TalkingHead` | built |
| Bans | `Abductions`, `UfoView` | built |
| Writing in the world | `TextBook`, `SignBoard`, `Fonts` | built |
| Chat commands | in the service they belong to; a shared registry is planned | 2 |
| Device, Webcam, Audio, OBS | one adapter each | 3 |
| Destruction | `DestructibleRegistry` | 4 |
| Cosmetics | `CosmeticsService`, `CosmeticCatalog` | built early |
| Nameplates, raid attribution | `NameplateService`, `NameTag` | built early |
| Achievement | `AchievementRegistry` | 5 |
| Mini-game | `IMiniGame` modules | 6 |

Interfaces that keep them apart: `INavigation` (paths), `IProfileStore` (profiles), `IWorldQuery` (what a behavior may ask), `IAgentBody` (what a behavior may move), `IGameEvent` (everything else).

**Rules.** Core never references Godot. Views read the simulation and never write to it. Twitch code never names an animation: it publishes an event, a mapping turns that into a behavior request, and the behavior names the animation. `Main.cs` is the only file that knows every subsystem.

## 5. Database schema

Each phase adds a migration, applied in a transaction after a backup. Ids are stable text: the Twitch user id (or `sim:...`), the scene id, the object id from the scene file.

**Version 1, implemented**

| Table | Key | Columns |
|---|---|---|
| `viewers` | `viewer_id` | display_name, first_seen, last_seen |
| `ostriches` | `viewer_id` | appearance (JSON), personality (JSON) |
| `statistics` | `viewer_id` | visits, active_s, rest_s, distance_m, meals, drinks, dances |
| `settings` | `key` | value (JSON) |
| `camera_presets` | `scene_id, name` | value (JSON) |
| `event_history` | `id` | at, kind, viewer_id, scene_id, summary |

**Version 2, implemented**

| Table | Key | Columns |
|---|---|---|
| `cosmetics` | `viewer_id, item_id` | worn_in (unique per viewer), unlocked_at, source |
| `redemptions` | `redemption_id` | viewer_id, reward_id, input, accepted, item_id, message, at |

**Version 3, implemented**

| Table | Key | Columns |
|---|---|---|
| `nameplates` | `viewer_id, plate_id` | at, source, detail (raiding channel) |
| `viewer_display` | `viewer_id` | chosen_plate, roles |
| `raids` | `raid_id` | raider_id, raider_name, viewers, plate_id, at |

**Planned**

| Phase | Tables |
|---|---|
| 2 | `processed_events(event_id, at)`, `commands(name, config)`, `event_mappings(event_type, config)`; lurk time in `statistics` |
| 3 | `webcam_displays(scene_id, object_id, transform, video)`, `obs_mappings(obs_scene, config)` |
| 4 | `scene_objects(scene_id, object_id, type, transform, health, stage, destroyed_at, destroyed_by)`, `damage_log(...)`, `repairs(...)`; damage counts in `statistics` |
| 5 | `achievements(viewer_id, achievement_id, progress, unlocked_at)` (the table `relationships(a, b, points, updated_at)` exists since 1.0.0-rc.4), `palette_mappings(...)` |
| 6 | `minigame_results(...)`, `stream_sessions(...)`, `incident_reports(...)` |

Login tokens never go in the database. They are encrypted with Windows DPAPI in a separate file.

**Safety.** Write-ahead logging. Writes are batched every 30 s on a background thread. The file is checked at every start. A damaged file is set aside and the newest usable backup restored. A database from a newer version is refused, not altered.

## 6. Event architecture

    Twitch ------------+                                  +-> views, activity feed
    Simulator ---------+-> Post -> [inbox] -> Drain -> handlers
    Devices (Phase 3) -+   any thread        main thread  +-> history, statistics

- `Post` is thread-safe. At most 200 events are delivered per frame, so a chat flood cannot stall rendering.
- A failing handler is logged and the others still run.

### Subscription shows and automatic camera

`SubscriptionReceived` -> `CelebrationDirector` -> `CelebrationStarted`, `CelebrationOnStage`, `CelebrationEnded`.

- The director brings the ostrich in (even when the farm is full), sends it to the fence and keeps the others waiting in order. One ostrich at a time.
- Perches are scene data (`perches`: top and ground). A scene without any uses its presentation area.
- The jump is part of `Locomotion`: a raised ostrich ignores the navigation mesh. However a show ends, the ostrich jumps back down.
- An interrupted journey is tried three times. A show that cannot start within 90 seconds is dropped.
- An anonymous gift has no viewer and therefore no ostrich.
- A gift to the community also produces one Twitch notification per recipient. Only the giver should be published as `SubscriptionReceived`.

`CameraCues` decides what the camera should show: fence before barn before gate before the streamer's own view. `EventSettings.GateFor` says whose arrival counts. While a show runs or waits, arrivals are skipped for good and a running gate shot ends, unless `GateDuring` is `PauseShow`: then the gate comes first and `CelebrationDirector.Paused` holds the time on the fence, 60 seconds per show at most, so that a raid cannot keep somebody up there. While `AtGate`, nobody is faded. `CameraRig` keeps the own view during a shot and saves only that one. If the streamer moves the camera, the cue is dismissed.

`SpeechText` removes control, invisible and direction-changing characters and stacked accents, applies the blocked words and shortens at whole characters. Bubbles are drawn in screen space and stay inside the picture.

`EntrySounds` chooses the sound for an arrival: the ostrich's own (`Appearance.EntrySound`), one for all, or `Jingle`, a melody computed from the viewer's id. One at a time, four waiting at most. `AlertHost.PlayEntry` sends it to the overlay page beside any alert, or plays it in the app when no page is connected.

### Twitch

- **Sign-in:** device code flow with a public client. The streamer approves in their own browser; no secret exists. Scopes: `user:read:chat`, `channel:manage:redemptions`, `channel:moderate`, `moderator:read:followers`. `channel:moderate` is what Twitch demands for hearing about bans; nothing is ever moderated.
- **Token:** refresh tokens of public clients work once, so the new one is stored before use. On Windows the file is encrypted for the current account (DPAPI). Elsewhere it stays in memory. It is never logged or put in the database.
- **Events:** EventSub over WebSocket: `channel.chat.message`, `channel.chat.notification`, `channel.raid`, `channel.ban`, `channel.unban`, `channel.follow`, `channel.channel_points_custom_reward_redemption.add`, `stream.online`, `stream.offline`, and three for messages removed by moderators. Duplicates are dropped by message id. A requested move to another connection keeps the old one until the new one has greeted. Silence, errors and lost connections lead to a new attempt with growing pauses.
- **Translation** (`TwitchEvents`) is pure. A community gift is celebrated once for the giver; the notices for each recipient are skipped. Anonymous gifts have no ostrich. Messages from a shared chat are skipped unless allowed.
- **Rewards:** only rewards created with this client ID are read or changed, and only after the streamer has switched that on. Redemptions are marked fulfilled or cancelled (refund). Those made while the app was closed are handled at the next start.
- **Threads:** the connection only posts to the bus. The reward list is replaced as a whole, so background threads can read it.

- **Live or not:** `StreamWatch` asks `Get Streams` every 1 to 10 minutes and listens to `stream.online` and `stream.offline`. No answer never counts as offline. An end is confirmed after 20 seconds. Twitch's list lags behind, so for six minutes after an announced end the announcement wins.
- **Checks in the app:** `TwitchConnection.Parts` holds the state of each subscription. `TwitchSamples` writes invented events in Twitch's form and sends them through `TwitchEvents`.

### Welcome screen, opening and closing

`Main` has two halves. The base (database, settings, rewards, Twitch account, `StreamWatch`, page server, tray icon) lives as long as the program. The farm (everything else) hangs under one node and is created by `OpenFarm`. The welcome screen draws its barn wall itself; the view beside it is `WelcomeFarm`. Every hub that outlives the farm has a `Scope`: it remembers its listeners before opening and drops the later ones on closing, so a closed farm can be freed. The addresses for OBS answer from the start.

`StreamSession` decides whose ostriches belong here: when a stream begins, whoever has not written since then goes home. After a restart in the same stream, `event_history` tells who was present.

`WelcomeFarm` stacks pictures made from the real farm: sky, clouds, land, ostriches behind the fence, fence, and the one on it. `--pictures-only=welcome` photographs each layer on black and on white, and `tools/welcome.py` works out its transparency from the two. The ostriches are `OstrichFigure`s in two small transparent viewports with the same camera. They follow simple routes with poses from `PoseLibrary`; there is no simulation and no path finding. `welcome.gdshader` gives pictures and ostriches the same evening light. Everything live is made in steps after the page is on screen, rests when the window is not in front, and is thrown away while the farm is open.

### Barn

The scene file names the building, the place on the ground and the area on top (`roof`). `HeightMap` measures the building of the current world from its model, and `RoofPath` finds a level, visible place and the way up. `FarmSimulation.Roof` moves an ostrich on top along when the world changes. `RoofDirector` keeps the line. It holds the ostrich with a held behavior, so a fence show can borrow it. The climb and the fence never share the camera: each waits for the other.

### Beds

`lurk` lies down at the first free place of `shelter` in the scene file, then `barn_front`, then nearby. `!lurk`, Put to bed and inactivity all use it. The next chat message ends it.

### Emotes

Twitch says which parts of a message are emotes. `Said` keeps a stand-in character for each, and `EmoteText` draws the picture in its place. Pictures come only from Twitch's picture server, by an id of letters, digits and underscores, are limited in size, and are kept until the program closes. Without a picture the name is written. Viewers cannot write a stand-in character themselves.

### Chat bubbles

`ChatBubbles` (core) decides which lines are shown, `BubbleLayer` draws them. The newest is placed first. Nothing covers whoever is on the fence.

### Alerts

    events -> AlertDirector (chooses, one at a time) -> AlertHost -> AlertServer -> page in the overlay window or OBS
                                                          +-> TalkingHead (WebP pictures) --+

- **Why a page:** Godot has no web view and plays only one video format. YouTube allows playback only in its own player. A page works both as an OBS Browser source and as a window. The window is Edge in app mode with its own data folder, so nothing has to be installed.
- **`AlertBook`** is the streamer's list, saved in `settings` under `alerts`. Places are fractions of the picture. `AlertFacts.Fill` replaces placeholders and drops lines whose value is unknown.
- **`AlertServer`** listens on this computer only, serves only listed files under hashed names, checks the Host header and the origin of live connections, and never accepts commands. Text is always set as plain text. Links come only from the streamer.
- **One speaker:** of all connected screens one plays sound, OBS first. Only that one reports when sound and video are over.
- **`TalkingHead`** renders 512 x 512 in a small scene of its own, 24 pictures per second, only during an alert. `OstrichFigure` is shared with the farm, so colours, cosmetics and styles match. A screen that has not drawn the last picture skips the next.
- **Pictures and sounds** are files or links. `MediaLink.For` accepts web addresses without a known ending when the field already says what is expected, and points YouTube links to the video field.
- **Without a screen** alerts are skipped, not saved up.
- **Twitch:** follows need `moderator:read:followers`. Bits are read from the chat message. Anonymous gifts are `AnonymousGift`: an alert, but no ostrich.
- **Formatting:** `RichText` keeps one style per letter and is saved with marks such as `[b]`. Only the streamer's text is parsed; `Fill` puts the viewer's words in afterwards as plain letters, so chat cannot format anything. The page receives finished runs and sets them as text.
- **Capsules:** `Capsule` works out bubble, cloud, sign, ribbon and burst as polygons for every size. Card, framed board and ticket hold several things and come first for the backdrop, the shape behind a whole alert. `capsules.js` has the same rules for the page, and a test compares both point by point. Bubble and cloud point at the talking ostrich only when they hold nothing but `{message}`.
- **Editor:** `LayoutEditor` has a tab per part. `RichEdit` is the text field, drawn with the same `RichLayout` as the preview. The included alerts have fixed ids and cannot be removed.

### Commands of the streamer

`TwitchEvents` passes every message that begins with `/` or `!` on as `ChatCommand`, before the accounts without an ostrich are left out. `OwnerCommands` acts only if the sender's user id is that of the signed-in account, or the login is that of the developer and `commands.developer` is on. Both come from Twitch, never from the text or the display name. It reaches cosmetics, nameplates, looks, shape and camera scenes, and nothing else. Lent things live in `Wardrobe.Shown`, `PlateCollection.Lent` and `OstrichProfile.Borrowed`, which are never saved.

### Word list

`WordList` turns the file into one expression without backtracking, so that no message can make it slow. Letters may be repeated or replaced, never left out: with one letter less a slur can be a country. `WordFile` keeps the file beside the database, reads it again when it changes, and replaces it with a newer list only if nobody has edited it.

### Only their own words

An ostrich stands for a real chatter and never says anything that chatter did not write. This holds for every new feature:

- The speech bubble is for `Message` only. What the app says about an event ("resubscribed for 5 months") stands on a caption plate, or nowhere.
- Without a message there is no bubble, and the beak of the talking ostrich moves only while `{message}` is shown.
- Tests with a text use an invented viewer (`AlertForms.Invented`); a real chatter's name is refused.

### World and look rewards

`LookRewards` handles rewards of the kinds `World` and `Look`: typed, random or certain. An unknown name, the current world, or a change during the rest time (`pause`) is refunded. A world change waits for a show on the fence, 60 seconds at most. `WorldDirector.By` says who chose the world.

`Color`, `Size` and `Build` go the same way. `Paint` reads what a viewer typed and keeps every size within 70 to 140 percent, height within 80 to 120. `LookPlan` is what the streamer has built: each of look, colors and shape is "keep" unless chosen. A reward that would change nothing is refunded. "Original" is computed again from the viewer's id, so nothing has to be stored for it.

### The streamer's own redeems

Rewards that Ostrich Farm did not create arrive as `OtherRewardRedeemed`. `OwnRedeems` counts those the streamer has added, by title, and `Alert.OwnReward` ties an alert to one. `TwitchConnection.AskOwnRewards` only reads the list.

### Browser sources

    Picture ---------+                                     +-> /farm
    BottomPicture ---+-> pack.gdshader -> readback -> JPEG -+-> /bottom     (own threads)

- `FarmSources` offers the normal picture and the bottom overlay. The second is `OverlayFarm`, and only runs while a browser, the broadcast window or the settings page shows it, plus ten seconds.
- **Transparency:** JPEG has none, so the lower half of a see-through picture holds how solid each point is. The page puts both together with WebGL, or slowly without it.
- **Never in the way:** pictures are fetched with `TextureGetDataAsync` and packed in tasks. A browser that has not drawn two pictures yet gets no third, so nothing piles up.
- **Minimised:** Godot stops drawing when no window can be seen. `FarmSources` then calls `RenderingServer.ForceDraw` at the source's frame rate, but only while a source is in use. On Windows it also switches off power throttling for the process.
- **Why not video:** an encoder would need a large extra program. JPEG over localhost costs bandwidth that does not matter and gives a picture at once.

### System tray

`TrayIcon` minimises the window, then hides it with `ShowWindow`. The way back is the icon, its menu, or a second start: a named event per database lets the second copy wake the first and end.

### Holding a behavior

A request with `Hold` is remembered by `BehaviorController`. Standing behaviors never end; moving ones start again. It runs at viewer-command priority, so a fence show can interrupt it, and it resumes afterwards. `Clear` and going home end it.

### Bans

`ViewerBanned` -> `Abductions`: the viewer leaves every line, the UFO flies in, lifts the ostrich and leaves. The viewer is barred until `ViewerUnbanned`, the end of the timeout, or a restart (Twitch itself keeps them from chatting).

### Friends, chatty ostriches and mentions

`SocialLife` listens to chat. Nobody is made to say anything: messages only decide where ostriches walk.

- **Mentions** come from Twitch's own marking, or from an @ and the name of a chatter in the farm. Both ostriches are asked to `meet`. Whoever is still walking in, or busy with something more important, is asked again for 30 seconds.
- **Chatty** is a walk to the front fence after several messages in a short time. Six at a time at most.
- **Points** are kept per pair in the table `relationships`: one for a message, two for an answer within five minutes, at most one message in 8 seconds. The levels and how often friends seek each other are in `relationships.json`. Seeking is a chance at each decision of an ostrich, never more than 85%, so nobody is glued to anybody.

### Keeping apart

Each ostrich is a circle on the ground. `Around` looks ahead along the path and steers past whoever will be in the way, always to the same side when two meet head on. `KeepApart` then separates those who still touch. An ostrich with an aggression above 0.6 shoves a milder one aside, once in 50 seconds at most. Those who walk through the gate let each other through, and sleepers in the barn are not obstacles.

### Vehicle

- **Ground.** `FarmScene.Surface` gives the height of the land as it is drawn, plus the far scenery as a height map that is worked out once per world. Floating things such as clouds or fireworks do not count. Slopes up to about 50 degrees can be driven, anything steeper is a wall. Over a crest the vehicle flies.
- **Edge.** It bounces off the edge of `DriveArea`, 10 m inside the land that exists, in the air too. At high speed it moves in up to 24 steps per picture step, so it cannot jump through anything.
- **Asleep.** Parked, and with everything it hit at rest, nothing is computed.

`Yard` is a small rule set of its own, 60 steps per second, independent of Godot: a sliding car made of three circles against boxes and circles. Four kinds of object: solid, fence (breaks), topple (falls over), push. Bumped ostriches slide and hop inside their walking area.

- **Walking areas never change.** Broken fences remain obstacles for paths. When things have come to rest, moved crates, fallen props and the parked vehicle are added and paths are planned anew.
- **The fence section under the show** holds while somebody is on it, and mends itself if a show begins there.
- **Nothing is saved.** `Reset` runs with every world.
- **Wheels** are cut out of the one-piece models by position (`ride.wheels` in `worlds.json`), which also gives the width, place and tread of the marks.

### Updates and reports

`UpdateCheck` (core) asks GitHub for the latest release of the repository in `config/release.json`, 5 seconds after the start and then daily. It accepts only `OstrichFarm-Setup-VERSION.exe` from that repository with a stated size and SHA-256, downloads after a click, checks both, and never starts anything. `Main.Install` starts the installer after another click and closes the app. A test version such as 1.0.0-rc.2 is offered like any other, unless it is marked as a pre-release on GitHub, which leaves those out of "latest". Only higher numbers are offered, so numbers never go down.

`Feedback` builds the link of the developer's form. Windows limits the length of links, so long reports are also copied. The app itself sends nothing.

### Finished program

`tools/release.sh` exports with Godot's release template and .NET, adds the folder `web` and packs installer (NSIS, per user) and .zip. Browsers need the original pages, sounds and fonts, but Godot packs converted ones, so `Release.Shared` finds them in `web`, or in the project when started from the source. The workflow Build, started by hand or by a tag, builds everything on GitHub, installs it on Windows there and runs the acceptance test in it.

## 7. Scenes and assets

A scene is one JSON file: bounds, spawn, entry, exit, presentation area, places (`feed`, `water`, `shelter`, `curiosity`, `kickable`), objects, fence runs, scenery, paths, light and cameras. The loader knows nothing about farms. A new environment is a new file plus models, and code only where something behaves differently (the Moon's gravity).

Every object has an id such as `fence.back.07`. Shipped files are templates and are never written to. Changes made by users or ostriches are stored as per-scene differences in the database (Phase 4), so a reset means deleting the differences.

`props.json` maps an object type to a model and collision boxes. A missing model appears as a pink box with a warning.

**Ostrich model.** One mesh, one material, 22 bones. The mesh marks colour regions and each bird supplies its own five colours, so palettes never touch the model. Animation is computed rather than played from clips: every bird has its own timing, and leg IK keeps planted feet in place at any speed. An artist can replace `ostrich.glb` if the bone names stay the same.

### Worlds

A world (`WorldConfig`, `config/worlds.json`) is a look, not a scene. All of them share the farm's layout, colliders, navigation, camera presets and fence perch, so changing one never moves or interrupts an ostrich and no path is recalculated.

- **Models.** `WorldModels` uses `models/worlds/<id>_<part>.glb` if it exists (hall, tower, mark, rotor, fence, post, arch, ride, figure, trees, back). Otherwise it uses the farm's model with the world's colour map applied to its vertex colours. Genres have complete sets; holidays decorate the farm.
- **Light.** Without `mood` the time of day decides. With it the world sets sun, sky, fog, stars and glow. Night behaviour follows the clock only, so nobody goes to bed because Horror is dark.
- **Surfaces.** `prop.gdshader` is shared by all props. UV.x holds how strongly a surface shines.
- **Weather.** One GPU particle emitter, scaled by `performance.weatherAmount`.
- **Change.** `WorldDirector` (a layer above bubbles in Stage) loads the models in the background, covers the picture with the target world's effect in `transitions.gdshader`, exchanges the world at full cover, waits a few frames, and reveals it. Transition numbers must be unique; the catalog refuses duplicates.
- **Programs.** `ProgramWatcher` reads process names and the front window every 1.5 s on a background thread, only while rules exist. It never opens another process. `WorldSelector` (core, no Godot) decides: front program, else the one already in charge, else the first running one in the list, else the streamer's own world, each after a settable delay. Automatic changes wait up to 60 s for a fence show.

- **Pizzas.** `pizzas` of a world lists signs whose toppings the streamer chooses (`worlds.pizza` in the settings). `Pizza.Spots` places them the same way every time and keeps the middle free for writing; `PizzaSigns` draws one group per topping.

### Measurements

`Diagnostics` ends each part of the start with `Step`, takes one sample per second and keeps ten minutes. `WorldDirector.Loaded` reports each change. Work is files, building and the first four pictures; the chosen length of the transition is listed apart. The graphics card is only measured while the page is open or a recording runs. Recordings are CSV files in the log folder, and neither they nor the report contain viewer names.

`Performance.Measure` off stops all of it and drops the history.

### Drawing only when somebody looks

`BroadcastOutput.Drawing` is on while the preview is shown, the broadcast window is open or a browser asks for the farm (`FarmSources` decides). Otherwise both viewports rest and only the simulation runs.

### Spotlight

While a show is on stage, `FlockView` fades every other view. Faded birds use a two-pass material: depth first, then colour, so they turn evenly transparent and do not show their own insides.

### Ostrich styles

`OstrichStyles` holds one `OstrichLook` per style: models plus solid and see-through materials, made on first use. All shaders are assembled from `ostrich_looks.gdshaderinc` with switches, so the spotlight fade works in each style. Skeleton, balloon and low-detail models share the bones of `ostrich.glb`. `MeshForge` makes voxels and separate faces from any model at run time, cosmetics included. The mix picks a style from a hash of the viewer id. `Appearance.Style` gives one ostrich its own look.

### Finished picture

`Stage` renders the 3D scene. `Picture` draws it through `filter.gdshader` and adds bubbles and transitions; both windows show `Picture`. Its colours are multiplied by their transparency. The filter corrects half-transparent pixels, which the renderer would otherwise leave too bright.

### Bottom overlay

`OverlayFarm` is a world of its own: fence, shadow ground, a copy of the farm's sun, an orthographic camera 7 degrees from level, and its own `FlockView` and `BubbleLayer` with the sizes from `overlay` in the settings. The farm has no special cases for it.

`StripFlock` (core) moves the ostriches. It is a second `FarmSimulation` with `mirror: true`, so nothing is counted or saved, on an open field (`StripField`) and with an event bus of its own. Five times a second it follows the farm: who is there, who is asleep, who was told to do something, who has the fence. Everything else an ostrich decides here by itself. The profile is the same object, so looks and cosmetics change in both.

The field is `28 m / size` wide, so sizes stay natural and only the camera steps back. That keeps speed, distance and fence in proportion without any scaling. One can jump on the fence every 2.5 m, at the nearest free place. Names stand on the head instead of across it, because at small sizes they are larger than the ostrich.

### Twirl

`CelebrationDirector` starts `Locomotion.StartTwirl` when the ostrich on the fence has nothing to say, or after its message had time to be read, and never right before the jump down.

### Control window

`Skin` lists the themes. The accent comes from the world on screen, the theme or the streamer (`look` in the settings), and `Skin.Fit` changes its brightness until the contrast with the panel is at least 4.6. `Ui.Paint` registers how each style gets its colour; `Use` and `SetAccent` run them again, and `Ui.Recolor` follows with the colours that single controls have of their own. Pages are built when they are first needed, or one by one shortly after opening. Only the open page is in the tree. Pages list their settings (`SettingEntry`) for the search. The Dashboard's sections can be moved (`Page.Order`, kept by title). Sizes, folded groups and the tray switch are in `layout` of the settings; `Splitter` changes the wanted size and `AdminPanel.Arrange` applies what the window allows. Each of the three columns scrolls for itself, so no column can push another out of the window; `AdminPanel.Unreachable` checks this for every page in three window sizes. A click on an ostrich goes to `Page.Takes` of the open page first. Whether a window opens with the farm is `WindowStart`; `Main.RememberWindows` notes which are open. Things from outside always come with `Ui.ShowFolder`. Fonts are Atkinson Hyperlegible Next and Bricolage Grotesque (SIL Open Font License, texts in `assets/ui`).

### Cosmetics

Four slots: hat, glasses, neck, back. One item per slot. 52 items in `cosmetics.json`.

- **Nothing is automatic.** A new ostrich has an empty wardrobe. Items come only from a channel point redemption or from the administrator.
- **Unlocks are permanent.** Wearing and owning are separate, so a new hat never destroys the old one.
- **Flow:** `RewardRedeemed` -> `CosmeticsService` unlocks and wears -> saved at once -> `RewardResolved(accepted)`. The Twitch connection marks accepted redemptions as fulfilled and cancels the others, which refunds the points.
- **Refunded:** unknown or ambiguous names, wrong kind of item, already owned, retired items.
- **Not refunded, ignored:** the same redemption delivered twice, and rewards that are not ours.
- **Rewards are per slot, with the item name typed by the viewer.** Twitch limits a channel to 50 custom rewards, so one reward per item would not fit. Single-item rewards are still possible (`"grant": "item"`).
- **Ostrich Farm must create the rewards itself.** Twitch only lets the application that created a reward cancel its redemptions.
- **Models** are skinned to the ostrich skeleton, so they follow every animation. Hats hide the head feathers.
- `!wear ITEM` and `!takeoff ITEM | SLOT | all` move owned items. They join the shared command registry later.

### Nameplates

16 designs in `nameplates.json`: 2 redeemable, 10 raid, broadcaster, moderator, VIP, first-time. `NameplateService` decides which one is shown, in this order:

1. The viewer's own choice (redeemed, `!plate NAME`, or set by the administrator)
2. Broadcaster, then moderator, then VIP: from the chat badges, for as long as the role lasts
3. The latest raid they came with
4. First visit to the farm, during that visit only
5. Plain name

**Raids.** Each new raid takes the next of the ten designs, and the order continues across restarts. The caption names the raiding channel, so raids stay distinguishable after the tenth.

**Who is a raider.** Twitch reports the raider and the number of viewers, not their names. A chatter gets the raid plate if all of this is true:
- they speak within 10 minutes of the raid (adjustable),
- they were not seen earlier in this stream,
- they are not the broadcaster, a moderator or a VIP of this channel,
- the raid has places left (its viewer count).

A regular who first speaks just after a raid can therefore be mistaken for a raider. A later version can publish `ViewersPresent` from Get Chatters (permission `moderator:read:chatters`), which rules out everyone already connected, silent or not.

**First-time** means first time in Ostrich Farm. EventSub chat messages do not carry Twitch's own first-message flag.

**Drawing.** A shader stretches a 640x192 picture to any name length by repeating its middle. All plates share one material. In crowds the nearest names win. `nameplates.range` goes from the front edge of the farm (0, only the fence) to its far end, measured for each camera. At 1 every name is shown: depth is ignored, and names in the way move up.

## 8. Behavior state machine

    choose --> travel --> perform --> finished --> resume what was paused, or choose
                 |           |
                 +-----------+--> interrupted by an equal or higher priority

**Choosing:** `weight x personality x needs x night`, then a weighted random pick.

- Personality: `e^(k * 2 * (trait - 0.5))`. A trait of 0.5 is neutral.
- Needs, positive k: `0.03 + k * need^2`. Nearly zero until the need builds up.
- Cooldowns per ostrich. The previous behavior is four times less likely.

**Priorities**, highest first, as in section 9 of the specification: administrative, navigation recovery, major event, mini-game, viewer command, lurking, environmental, needs, social, idle. A tie goes to the newer request.

**One active behavior per ostrich**, so movement and animation cannot conflict. Sleeping and lurking are resumable: an event pauses them.

**When stuck:** accept a near miss, try another route twice, give up and do something else, and only after five failures at one spot move the ostrich.

Needs only steer choices. Nothing gets worse for a viewer who is away.

## 9. Performance targets

Reference: 1920x1080, 60 fps, 50 ostriches, medium quality.

| Measure | Target | Measured in Phase 1 |
|---|---|---|
| Simulation, 50 ostriches | under 0.5 ms per frame | 0.2 to 0.7 ms |
| Animation, 50 ostriches | under 1.5 ms per frame | 0.2 to 0.6 ms |
| Longest decision burst | 10 or fewer birds in one frame | 3 |
| Draw calls | under 500 | about 290 |
| Memory | under 500 MB | about 240 MB with graphics |
| GPU time on the streaming PC | under 4 ms | **not measured: needs your PC** |
| Saving, cost to the simulation thread | under 5 ms for 50 viewers | 13 ms for 1,000 viewers |

How the work is kept small: an ostrich looks around for others 20 times a second instead of in every picture, neighbours come from a fixed board of 64 x 64 squares, and the walking area is also kept as squares of 0.25 m, so that "is this spot allowed" needs no question to the navigation server. Events, cooldowns and values are passed on without making garbage.

### Hostile conditions

What the app saved itself is read leniently (`Json.Saved`, `GameSettings.Restore`): an unreadable part goes back to its default, the rest stays. Files that ship with the app are read strictly, so that a typing error is noticed. `--monkey=ROUNDS --seed=N` with the smoke test does random things, including nonsense names and settings, and checks after each round that everything is in order. `--endurance` changes worlds and reopens the farm again and again and watches memory.

## 10. Plan

| Phase | Order of work | Done when |
|---|---|---|
| 1 Core | built | see phase report |
| 2 Twitch | built: login, EventSub, rewards, bans, `!lurk`. Open: a shared command registry with cooldowns and permissions | Criteria 12 to 15 pass live and simulated |
| 3 Production | webcam capture prototype; display object; audio; OBS | 9, 10 and 20 pass |
| 4 Sandbox | destructible component; physics debris; fence openings; saved damage; repair | 16 and 17 pass |
| 5 Community | statistics, achievements, palette mapping, relationships | A viewer earns, keeps and wears something |
| 6 Content | event scheduler; racing; second scene; incident report | A scene was added without changing the core |
| 7 Finish | scene editor; profiling on real hardware; installer (built) | Installs on a clean PC |
