-- Launch records are independent from match outcomes and can be reset or
-- exported without touching an account's competitive statistics.
CREATE TABLE tide_platform_game (
    id text PRIMARY KEY CHECK (id ~ '^[a-z][a-z0-9_-]{0,47}$'),
    title text NOT NULL CHECK (char_length(btrim(title)) BETWEEN 1 AND 64),
    genre text NOT NULL CHECK (char_length(btrim(genre)) BETWEEN 1 AND 48),
    description text NOT NULL CHECK (char_length(description) <= 240),
    available boolean NOT NULL DEFAULT false,
    display_order int NOT NULL DEFAULT 100 CHECK (display_order BETWEEN 0 AND 9999),
    revision bigint NOT NULL DEFAULT 1 CHECK (revision > 0)
);
INSERT INTO tide_platform_game (id,title,genre,description,available,display_order)
VALUES ('tideworks','潮界工事','即时战略',
    '在潮汐交替的群岛采集潮晶、拓建基地，指挥两大阵营争夺航道。支持单人练习、多人对战和合作迎战电脑。',true,10);

CREATE TABLE tide_platform_activity (
    player text NOT NULL REFERENCES tide_player(id) ON DELETE CASCADE,
    game text NOT NULL REFERENCES tide_platform_game(id),
    first_played timestamptz NOT NULL DEFAULT now(),
    last_played timestamptz NOT NULL DEFAULT now(),
    launches int NOT NULL CHECK (launches > 0),
    PRIMARY KEY(player,game),
    CHECK (last_played >= first_played)
);
CREATE INDEX tide_platform_recency ON tide_platform_activity(game,last_played DESC);

-- UTC dates allow cross-day unique-player counts without storing every click.
CREATE TABLE tide_platform_daily (
    day date NOT NULL,
    game text NOT NULL,
    player text NOT NULL,
    launches int NOT NULL CHECK (launches > 0),
    PRIMARY KEY(day,game,player),
    FOREIGN KEY(player,game) REFERENCES tide_platform_activity(player,game) ON DELETE CASCADE
);
CREATE INDEX tide_platform_daily_player ON tide_platform_daily(player,game);

