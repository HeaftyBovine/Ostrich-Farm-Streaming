namespace OstrichFarm.Core.Persistence;

/// <summary>
/// Ordered schema changes. Never edit a released entry: append a new one. Tables for later phases are
/// described in docs/DESIGN.md and are added by the migration of the phase that uses them.
/// </summary>
public static class Migrations
{
    public static readonly string[] All =
    [
        // 1 - Phase 1: viewers and their ostriches, settings, camera presets, event history
        """
        CREATE TABLE viewers (
            viewer_id     TEXT PRIMARY KEY,
            display_name  TEXT NOT NULL,
            first_seen    TEXT NOT NULL,
            last_seen     TEXT NOT NULL
        ) WITHOUT ROWID;
        CREATE TABLE ostriches (
            viewer_id     TEXT PRIMARY KEY REFERENCES viewers(viewer_id) ON DELETE CASCADE,
            appearance    TEXT NOT NULL CHECK (json_valid(appearance)),
            personality   TEXT NOT NULL CHECK (json_valid(personality))
        ) WITHOUT ROWID;
        CREATE TABLE statistics (
            viewer_id     TEXT PRIMARY KEY REFERENCES viewers(viewer_id) ON DELETE CASCADE,
            visits        INTEGER NOT NULL DEFAULT 0,
            active_s      REAL NOT NULL DEFAULT 0,
            rest_s        REAL NOT NULL DEFAULT 0,
            distance_m    REAL NOT NULL DEFAULT 0,
            meals         INTEGER NOT NULL DEFAULT 0,
            drinks        INTEGER NOT NULL DEFAULT 0,
            dances        INTEGER NOT NULL DEFAULT 0
        ) WITHOUT ROWID;
        CREATE TABLE settings (
            key           TEXT PRIMARY KEY,
            value         TEXT NOT NULL CHECK (json_valid(value))
        ) WITHOUT ROWID;
        CREATE TABLE camera_presets (
            scene_id      TEXT NOT NULL,
            name          TEXT NOT NULL,
            value         TEXT NOT NULL CHECK (json_valid(value)),
            PRIMARY KEY (scene_id, name)
        ) WITHOUT ROWID;
        CREATE TABLE event_history (
            id            INTEGER PRIMARY KEY,
            at            TEXT NOT NULL,
            kind          TEXT NOT NULL,
            viewer_id     TEXT,
            scene_id      TEXT,
            summary       TEXT NOT NULL
        );
        CREATE INDEX event_history_at ON event_history(at);
        """,
        // 2 - Cosmetics and the channel point redemptions that unlock them
        """
        CREATE TABLE cosmetics (
            viewer_id     TEXT NOT NULL REFERENCES viewers(viewer_id) ON DELETE CASCADE,
            item_id       TEXT NOT NULL,
            worn_in       TEXT,
            unlocked_at   TEXT NOT NULL,
            source        TEXT NOT NULL,
            PRIMARY KEY (viewer_id, item_id)
        ) WITHOUT ROWID;
        CREATE UNIQUE INDEX cosmetics_one_per_slot ON cosmetics(viewer_id, worn_in) WHERE worn_in IS NOT NULL;
        CREATE TABLE redemptions (
            redemption_id TEXT PRIMARY KEY,
            viewer_id     TEXT NOT NULL,
            reward_id     TEXT NOT NULL,
            input         TEXT NOT NULL,
            accepted      INTEGER NOT NULL,
            item_id       TEXT,
            message       TEXT NOT NULL,
            at            TEXT NOT NULL
        ) WITHOUT ROWID;
        """,
        // 3 - Nameplates and raids
        """
        CREATE TABLE nameplates (
            viewer_id     TEXT NOT NULL REFERENCES viewers(viewer_id) ON DELETE CASCADE,
            plate_id      TEXT NOT NULL,
            at            TEXT NOT NULL,
            source        TEXT NOT NULL,
            detail        TEXT NOT NULL,
            PRIMARY KEY (viewer_id, plate_id)
        ) WITHOUT ROWID;
        CREATE TABLE viewer_display (
            viewer_id     TEXT PRIMARY KEY REFERENCES viewers(viewer_id) ON DELETE CASCADE,
            chosen_plate  TEXT,
            roles         INTEGER NOT NULL DEFAULT 0
        ) WITHOUT ROWID;
        CREATE TABLE raids (
            raid_id       TEXT PRIMARY KEY,
            raider_id     TEXT NOT NULL,
            raider_name   TEXT NOT NULL,
            viewers       INTEGER NOT NULL,
            plate_id      TEXT NOT NULL,
            at            TEXT NOT NULL
        ) WITHOUT ROWID;
        """,
        // 4 - Friendships. Without references, because somebody can be talked to who has never been on the farm.
        """
        CREATE TABLE relationships (
            viewer_a      TEXT NOT NULL,
            viewer_b      TEXT NOT NULL,
            points        INTEGER NOT NULL,
            at            TEXT NOT NULL,
            PRIMARY KEY (viewer_a, viewer_b),
            CHECK (viewer_a < viewer_b)
        ) WITHOUT ROWID;
        CREATE INDEX relationships_b ON relationships(viewer_b);
        """,
    ];
}
