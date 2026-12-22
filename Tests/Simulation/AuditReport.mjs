import fs from 'node:fs';
import path from 'node:path';
import assert from 'node:assert/strict';

const [out,geometry,pace]=process.argv.slice(2);
if(!pace){console.error('node Tests/Simulation/AuditReport.mjs <report> <openingaudit> <paceaudit>');process.exit(2);}
fs.mkdirSync(out,{recursive:true});
function load(folder,file) {
    const rows=fs.readFileSync(path.join(folder,file+'.csv'),'utf8').trim().replace(/^\uFEFF/,'').split(/\r?\n/);
    const keys=rows.shift().split(',');
    return rows.filter(Boolean).map(line=>{
        const values=line.split(',');
        assert.equal(keys.length,values.length,'bad '+file+' field count');
        return Object.fromEntries(values.map((s,i)=>[keys[i],s==='True'?true:s==='False'?false:s!==''&&isFinite(+s)?+s:s]));
    });
}
function save(name,records) {
    assert(records.length>0,'empty '+name);
    const keys=Object.keys(records[0]);
    fs.writeFileSync(path.join(out,name+'.csv'),[keys.join(','),...records.map(r=>keys.map(k=>r[k]??'').join(','))].join('\n')+'\n');
}
const mean=(values,n=3)=>values.length?+(values.reduce((a,b)=>a+b,0)/values.length).toFixed(n):null;
const avg=(rows,key,n=3)=>mean(rows.map(row=>row[key]).filter(x=>Number.isFinite(x)&&x>=0),n);
const diff=(rows,key)=>mean(rows.map(r=>r[key]).filter(Number.isFinite));
const biggest=(rows,key)=>Math.max(...rows.map(r=>Math.abs(r[key])));
const count=(rows,ok)=>rows.filter(ok).length;
const all=load(geometry,'sites');
const money=load(geometry,'economy');
const games=load(pace,'matches');
const pilots=load(pace,'sides');
const stats=load(pace,'passives');
const ticks=load(geometry,'checkpoints');
const maps=[...new Set(games.map(g=>g.map))].sort((a,b)=>a-b);
assert(maps.length===6||maps.length===7,'incomplete historical or classic map series');
assert.deepEqual(maps,Array.from({length:maps.length},(_,i)=>i));
assert.deepEqual([...new Set(all.map(row=>row.map))].sort((a,b)=>a-b),maps,'different geometry and pace maps');
assert.equal(games.length,maps.length*2*3*4);
assert.equal(pilots.length,games.length*2);
assert(games.every(g=>g.verified),'match verification missing');
assert(money.every(g=>g.verified),'opening verification missing');
assert.equal(money.length,all.length*6);
assert.equal(ticks.length,money.length*12);
assert(money.every(r=>r.at180===r.total&&r.credits===1200+r.total-r.spent));
const geometryKey=(map,n,seat)=>[map,n,seat].join('/');
const geography=new Map(all.map(m=>[geometryKey(m.map,m.seats,m.seat),m]));
function pairRows(rows,group,baseline) {
    const idx=new Map(rows.map(r=>[group(r),r]));
    assert.equal(idx.size,rows.length,'non-unique input key');
    return rows.map(r=>{const other=idx.get(baseline(r));assert(other,'missing opposite case');return [r,other];});
}
const compare=(a,b,columns,prefix='')=>Object.fromEntries(columns.map(c=>[prefix+c,+((a[c]-b[c]).toFixed(4))]));
const geometryCompare=[];
for(const a of all.filter(m=>m.seat<m.opposite)){
    const b=geography.get(geometryKey(a.map,a.seats,a.opposite));assert.equal(b.opposite,a.seat);
    geometryCompare.push({map:a.map,seats:a.seats,left:a.seat,right:b.seat,asymmetricCells:a.asymmetricCells,
        unmatchedOre:a.unmatchedOre,unmatchedStart:a.unmatchedOwn,
        ...compare(a,b,['initialStock','knownStock','within15High','within15Low','firstHigh','firstLow','nextHigh','nextLow',
            'opponentHigh','opponentLow','turbineSites','yardSites','beaconSites','visibleTiles'])});
}
save('geometry-left-minus-right',geometryCompare);
const key=r=>[r.map,r.seats,r.seat,r.faction,r.setup].join('/');
const moneyKeys=['firstIncomeSec','worker3Sec','worker4Sec','yardSec','emptySec','changeSec','maxGapSec','loads','at30','at60','at90','at120','at180',
    'distance','waitPct','maxWaitTicks','stuckPct','idlePct','overlapPairs','packedPct','routeFailures'];
const deltas=[];
function cashPair(test,a,b) {
    deltas.push({test,map:a.map,seats:a.seats,seat:a.seat,faction:a.faction,setup:a.setup,otherSeat:b.seat,otherFaction:b.faction,otherSetup:b.setup,
        ...compare(a,b,moneyKeys),damaged:a.damage>0||b.damage>0});
}
for(const [a,b] of pairRows(money,key,r=>key({...r,faction:1-r.faction})))if(a.faction===1)cashPair('windMinusUnion',a,b);
for(const [a,b] of pairRows(money,key,r=>key({...r,seat:geography.get(geometryKey(r.map,r.seats,r.seat)).opposite})))
    if(a.seat<b.seat)cashPair('leftMinusRight',a,b);
for(const [a,b] of pairRows(money,key,r=>key({...r,setup:'four'})))if(a.setup==='yard')cashPair('campusMinusFour',a,b);
save('paired-opening',deltas);
const income=[],differences=[];
for(const roster of ['duel','large','all'])for(const setup of ['two','four','yard']){
    const visible=r=>r.setup===setup&&(roster==='all'||(roster==='duel'?r.seats===2:r.seats>2));
    for(const faction of [0,1]){
        const records=money.filter(r=>visible(r)&&r.faction===faction);
        if(!records.length)continue;
        const row={roster,setup,faction,sides:records.length,damageCases:count(records,r=>r.damage>0)};
        for(const col of moneyKeys)row[col]=avg(records,col);
        income.push(row);
    }
    for(const test of ['windMinusUnion','leftMinusRight','campusMinusFour']){
        const records=deltas.filter(r=>visible(r)&&r.test===test);
        if(!records.length)continue;
        const row={roster,setup,test,pairs:records.length,damageCases:count(records,r=>r.damaged),cashLead60:count(records,r=>r.at60>0),
            cashTrail60:count(records,r=>r.at60<0),absMax60:biggest(records,'at60'),absMax180:biggest(records,'at180')};
        for(const col of moneyKeys)row[col]=diff(records,col);
        differences.push(row);
    }
}
save('opening-means',income);save('paired-means',differences);
const curves=[];
for(const seats of [2,4,8])for(const setup of ['two','four','yard'])for(const faction of [0,1])for(let t=300;t<=3600;t+=300){
    const rows=ticks.filter(r=>r.seats===seats&&r.setup===setup&&r.faction===faction&&r.tick===t);
    if(rows.length)curves.push({seats,setup,faction,seconds:t/20,sides:rows.length,minimum:Math.min(...rows.map(r=>r.income)),
        mean:avg(rows,'income'),maximum:Math.max(...rows.map(r=>r.income)),delivered:avg(rows,'deliveredLoads'),waitTicks:avg(rows,'waitTicks')});
}
save('income-curves',curves);
const results=[],breakdown=[];
const effortKeys=['yardSec','labSec','researchSec','firstQueueSec','firstWaveSec','waveSize','waves','orders','denials','trainOrders','yardSamples','blockedSamples',
    'queuedSamples','lowFundsSamples','lowPowerSamples','train30','train60','money30','money60','crossSec','approachSec','fireSec','hitSec','lossSec','coreHitSec',
    'contactForce','actions','repairs','baseHits','motionTicks','waitTicks','waitPct','maxWaitTicks','stuckPct','overlapPairs','pairsPer100Ticks','workerStuckPct',
    'workerIdlePct','produced','gathered','credits','spent','kills','losses'];
function facet(scope,value,filter) {
    for(const pairing of ['mixed','grayOnly','windOnly']){
        const rows=games.filter(g=>filter(g)&&(pairing==='mixed'?g.left!==g.right:pairing==='grayOnly'?g.left===0&&g.right===0:g.left===1&&g.right===1));
        if(!rows.length)continue;
        const mixed=pairing==='mixed',ids=new Set(rows.map(g=>g.game));
        results.push({scope,value,pairing,games:rows.length,grayWins:mixed?count(rows,r=>r.winnerFaction===0):null,
            windWins:mixed?count(rows,r=>r.winnerFaction===1):null,leftWins:count(rows,r=>r.winnerSeat===0),rightWins:count(rows,r=>r.winnerSeat===1),
            ties:count(rows,r=>r.winnerSeat<0),meanSeconds:mean(rows.map(r=>r.ticks/20)),routeFailures:rows.reduce((s,r)=>s+r.routeFailures,0),
            deferrals:rows.reduce((s,r)=>s+r.deferrals,0)});
        for(const group of [0,1]){
            const subset=pilots.filter(p=>ids.has(p.game)&&(mixed?p.faction:p.seat)===group);
            assert.equal(subset.length,rows.length);
            const row={scope,value,pairing,faction:mixed?group:subset[0].faction,seat:mixed?-1:group,games:subset.length,
                stalled:count(subset,r=>r.firstWaveSec<0),noContact:count(subset,r=>r.fireSec<0),didNotReach:count(subset,r=>r.approachSec<0),
                noTech:count(subset,r=>r.tech!==0&&r.researchSec<0)};
            for(const col of effortKeys)row[col]=avg(subset,col);
            breakdown.push(row);
        }
    }
}
facet('all','all',()=>true);
for(const mode of ['clock','count']){
    facet('mode',mode,g=>g.mode===mode);
    for(const route of [0,1,2])facet('mode-tech',mode+'-'+route,g=>g.mode===mode&&g.tech===route);
}
for(const route of [0,1,2])facet('tech',route,g=>g.tech===route);
for(const m of maps)facet('map',m,g=>g.map===m);
save('outcomes',results);
save('pace-means',breakdown);
const kits=[];
for(const a of stats.filter(a=>a.faction===0)){
    const b=stats.find(b=>b.faction===1&&a.kind===b.kind);assert(b);
    kits.push({kind:a.kind,price:a.price,grayHp:a.unitHp,windHp:b.unitHp,graySec:a.trainTicks/20,windSec:b.trainTicks/20,
        graySpeed:a.travelCellsPerSec,windSpeed:b.travelCellsPerSec,grayHits:a.ordinaryHits,windHits:b.ordinaryHits,
        armoredGray:a.protectedHits,armoredWind:b.protectedHits});
}
save('unit-pairs',kits);
const report={
    openingPairs:geometryCompare.length,openingMatches:new Set(money.map(r=>[r.map,r.seats,r.faction,r.setup].join('/'))).size,
    openingSeats:money.length,unmatchedRotations:count(geometryCompare,g=>g.unmatchedStart>0||g.unmatchedOre>0||g.asymmetricCells>0),
    initialStockGaps:count(geometryCompare,g=>g.initialStock!==0),
    knownStockGaps:count(geometryCompare,g=>g.knownStock!==0),
    opponentPathGaps:count(geometryCompare,g=>g.opponentHigh!==0||g.opponentLow!==0),
    dropToHomeGaps:count(geometryCompare,g=>g.firstHigh!==0||g.firstLow!==0),
    matches:games.length,replays:count(games,g=>g.verified),denied:pilots.reduce((s,r)=>s+r.denials,0),
    ties:count(games,r=>r.winnerSeat<0),outcomes:results.filter(r=>r.scope==='all'),
    controls:income.filter(r=>r.roster==='duel'),
    differences:differences.filter(r=>r.roster==='duel'),
    openingRowsWithDamage:count(money,r=>r.damage>0),
    sameKindExtraHits:count(kits,r=>r.grayHits>r.windHits),sameKindFewerHits:count(kits,r=>r.grayHits<r.windHits),
    scope:'Every result here is a controlled geometry or scripted game check. No learned or production AI controls these games.'
};
fs.writeFileSync(path.join(out,'summary.json'),JSON.stringify(report,null,2));
console.log('Opening seat records, mismatched rotations, stock gaps, verified games and rejected orders',
    report.openingSeats,report.unmatchedRotations,report.initialStockGaps,report.replays,report.denied);
console.log('Cross-faction games',JSON.stringify(report.outcomes.find(r=>r.pairing==='mixed')));
