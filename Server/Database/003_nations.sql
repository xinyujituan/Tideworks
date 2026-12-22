-- Historical factions 0 and 1 were fictional. Never backfill them as national choices.
-- A selection belongs to one settled human result and shares its transaction.
CREATE TABLE tide_nation_pick (
    match text NOT NULL,
    player text NOT NULL,
    faction smallint NOT NULL CHECK (faction BETWEEN 0 AND 11),
    PRIMARY KEY (match,player),
    FOREIGN KEY (match,player) REFERENCES tide_result(match,player) ON DELETE CASCADE
);

-- Preserve operator edits and visibility. Invalidate outstanding updates to the stock description.
UPDATE tide_platform_game
SET description='在潮汐交替的群岛采集潮晶、拓建基地。选择十二个国家之一，在开战前约定同盟，或按预设队伍与好友并肩作战。',
    revision=revision+1
WHERE id='tideworks' AND revision=1
  AND description='在潮汐交替的群岛采集潮晶、拓建基地，指挥两大阵营争夺航道。支持单人练习、多人对战和合作迎战电脑。';
