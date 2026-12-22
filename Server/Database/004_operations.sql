-- Preserve existing picks and the checksum of migration 003.
ALTER TABLE tide_nation_pick DROP CONSTRAINT tide_nation_pick_faction_check,
    ADD CONSTRAINT tide_nation_pick_faction_check CHECK (faction BETWEEN 0 AND 12);

-- Leave descriptions written by the operator untouched.
UPDATE tide_platform_game
SET description='从小队突围到指挥基地，完成四章剧情教学。选择十三个国家之一，和好友组队或独自挑战电脑。',
    revision=revision+1
WHERE id='tideworks' AND revision=2
  AND description='在潮汐交替的群岛采集潮晶、拓建基地。选择十二个国家之一，在开战前约定同盟，或按预设队伍与好友并肩作战。';
