CREATE TABLE IF NOT EXISTS schema_version (
    version INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS categories (
    id            INTEGER PRIMARY KEY AUTOINCREMENT,
    parent_id     INTEGER NULL REFERENCES categories(id) ON DELETE CASCADE,
    name          TEXT    NOT NULL,
    prefix        TEXT    NULL,
    default_layer TEXT    NULL,
    sort_order    INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS blocks (
    id              TEXT    PRIMARY KEY,
    name            TEXT    NOT NULL,
    category_id     INTEGER NOT NULL REFERENCES categories(id),
    dwg_path        TEXT    NOT NULL,
    thumb_path      TEXT    NULL,
    layer_template  TEXT    NULL,
    insert_scale    REAL    NOT NULL DEFAULT 1.0,
    explode_default INTEGER NOT NULL DEFAULT 0,
    remark          TEXT    NULL,
    version         TEXT    NULL,
    creator         TEXT    NULL,
    spec_ref        TEXT    NULL,
    units           INTEGER NOT NULL DEFAULT 0,
    created_at      TEXT    NOT NULL,
    updated_at      TEXT    NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_blocks_category ON blocks(category_id);
CREATE INDEX IF NOT EXISTS ix_blocks_name ON blocks(name);

CREATE TABLE IF NOT EXISTS tags (
    id   INTEGER PRIMARY KEY AUTOINCREMENT,
    name TEXT NOT NULL UNIQUE COLLATE NOCASE
);

CREATE TABLE IF NOT EXISTS block_tags (
    block_id TEXT    NOT NULL REFERENCES blocks(id) ON DELETE CASCADE,
    tag_id   INTEGER NOT NULL REFERENCES tags(id) ON DELETE CASCADE,
    PRIMARY KEY (block_id, tag_id)
);

CREATE TABLE IF NOT EXISTS favorites (
    block_id TEXT PRIMARY KEY REFERENCES blocks(id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS recent_uses (
    block_id TEXT PRIMARY KEY REFERENCES blocks(id) ON DELETE CASCADE,
    used_at  TEXT NOT NULL
);
