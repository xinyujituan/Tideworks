-- A single lobby writer holds a session advisory lock. All times use timestamptz.
CREATE TABLE IF NOT EXISTS tide_player (
    id text PRIMARY KEY, account text UNIQUE NOT NULL, nickname text NOT NULL, hash text NOT NULL,
    session_hash text UNIQUE, epoch bigint NOT NULL DEFAULT 1, expires timestamptz,
    created timestamptz NOT NULL DEFAULT now(), last_login timestamptz, seen timestamptz,
    banned_until timestamptz, test boolean NOT NULL DEFAULT false,
    games int NOT NULL DEFAULT 0, wins int NOT NULL DEFAULT 0, draws int NOT NULL DEFAULT 0,
    CHECK(games >= wins + draws AND wins >= 0 AND draws >= 0)
);
CREATE INDEX IF NOT EXISTS tide_recent_players ON tide_player(seen DESC);
CREATE TABLE IF NOT EXISTS tide_login (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    player text NOT NULL REFERENCES tide_player(id), at timestamptz NOT NULL DEFAULT now(),
    success boolean NOT NULL, device text NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS tide_logins_by_player ON tide_login(player,at DESC);
CREATE TABLE IF NOT EXISTS tide_notice (
    id text PRIMARY KEY, player text NOT NULL REFERENCES tide_player(id), at timestamptz NOT NULL DEFAULT now(),
    text text NOT NULL, room text NOT NULL DEFAULT '', seen boolean NOT NULL DEFAULT false
);
CREATE INDEX IF NOT EXISTS tide_pending_notices ON tide_notice(player,at DESC) WHERE NOT seen;
CREATE TABLE IF NOT EXISTS tide_appeal (
    id text PRIMARY KEY, player text NOT NULL REFERENCES tide_player(id), at timestamptz NOT NULL DEFAULT now(),
    text text NOT NULL, reply text NOT NULL DEFAULT '', replied_at timestamptz
);
CREATE INDEX IF NOT EXISTS tide_appeals_by_player ON tide_appeal(player,at DESC);
CREATE TABLE IF NOT EXISTS tide_friend (
    sender text NOT NULL REFERENCES tide_player(id), receiver text NOT NULL REFERENCES tide_player(id),
    created timestamptz NOT NULL DEFAULT now(), PRIMARY KEY (sender,receiver), CHECK (sender<>receiver)
);
CREATE INDEX IF NOT EXISTS tide_friend_incoming ON tide_friend(receiver);
CREATE TABLE IF NOT EXISTS tide_node (
    id text PRIMARY KEY, payload jsonb NOT NULL, updated timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS tide_room (
    id text PRIMARY KEY, payload jsonb NOT NULL, updated timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX IF NOT EXISTS tide_unique_live_match ON tide_room ((payload->'room'->>'matchId'))
    WHERE (payload->'room'->>'matchId') <> '';
CREATE TABLE IF NOT EXISTS tide_match (
    id text PRIMARY KEY, room text NOT NULL, node text NOT NULL, version text NOT NULL,
    seed int NOT NULL, map int NOT NULL, started timestamptz, ended timestamptz NOT NULL DEFAULT now(),
    winner int NOT NULL, ticks int NOT NULL, outcome text NOT NULL CHECK(outcome IN ('finished','void')),
    reason text NOT NULL, lineup jsonb NOT NULL, replay bytea, checksum text NOT NULL
);
CREATE INDEX IF NOT EXISTS tide_match_times ON tide_match(ended DESC);
CREATE INDEX IF NOT EXISTS tide_match_room ON tide_match(room);
CREATE TABLE IF NOT EXISTS tide_result (
    match text NOT NULL REFERENCES tide_match(id), player text NOT NULL REFERENCES tide_player(id),
    team int NOT NULL, result text NOT NULL CHECK(result IN ('win','loss','draw','void')),
    PRIMARY KEY(match,player)
);
CREATE INDEX IF NOT EXISTS tide_results_by_player ON tide_result(player,match);
CREATE TABLE IF NOT EXISTS tide_event (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    at timestamptz NOT NULL DEFAULT now(), kind text NOT NULL, room text NOT NULL,
    match text NOT NULL, node text NOT NULL, amount int NOT NULL DEFAULT 1, detail text NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS tide_event_times ON tide_event(at DESC,kind);
CREATE SEQUENCE IF NOT EXISTS tide_ticket_seq AS bigint;

