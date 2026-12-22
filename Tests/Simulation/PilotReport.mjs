import fs from 'node:fs';
import path from 'node:path';
import assert from 'node:assert/strict';

const [dest,data,reference]=process.argv.slice(2);
if(!data){console.error('node Tests/Simulation/PilotReport.mjs <output> <pilotmetrics> [reference games.csv folder]');process.exit(2);}
fs.mkdirSync(dest,{recursive:true});
function load(dir,file) {
    const rows=fs.readFileSync(path.join(dir,file+'.csv'),'utf8').trim().replace(/^\uFEFF/,'').split(/\r?\n/);
    const headers=rows.shift().split(',');
    return rows.filter(Boolean).map(line=>{
        const cols=line.split(',');
        assert.equal(cols.length,headers.length,'incomplete '+file);
        return Object.fromEntries(cols.map((s,i)=>[headers[i],s==='True'?true:s==='False'?false:isFinite(+s)?+s:s]));
    });
}
function save(file,rows) {
    if(!rows.length)return;
    const columns=Array.from(new Set(rows.flatMap(row=>Object.keys(row))));
    const body=[columns.join(','),...rows.map(r=>columns.map(k=>r[k]??'').join(','))].join('\n')+'\n';
    fs.writeFileSync(path.join(dest,file+'.csv'),body);
}
const mean=(arr,n=3)=>arr.length?+(arr.reduce((s,x)=>s+x,0)/arr.length).toFixed(n):null;
const avg=(arr,key)=>mean(arr.map(r=>r[key]).filter(Number.isFinite));
const count=(rows,f)=>rows.filter(f).length;
const games=load(data,'games');
const pilots=load(data,'pilots');
const phases=load(data,'phases');
const gameByNumber=new Map(games.map(g=>[g.game,g]));
const signature=r=>[r.map,r.seed,r.swap,r.unionAI,r.accordAI].join('/');
const sideOf=(id,seat)=>id+'/'+seat;
assert.equal(games.length*2,pilots.length);
assert(games.every(g=>g.verified));
const identity=new Map(pilots.map(p=>[sideOf(p.game,p.seat),p]));
assert.equal(identity.size,pilots.length);
const same=new Map(games.map(g=>[signature(g),g]));
assert.equal(same.size,games.length);
let matched=0;
if(reference) {
    const recorded=new Map(load(reference,'games').map(g=>[signature(g),g]));
    for(const g of games) {
        const old=recorded.get(signature(g));
        assert(old,'historical game missing');
        for(const key of ['hash','winnerFaction','ticks'])assert.equal(g[key],old[key],'changed '+key+' in controlled game '+g.game);
        matched++;
    }
}
const early=['buildSec','factoryStartSec','factorySec','firstTrainSec','researchSec','forward','offset','laneClearance',
    'yards','expansions','orders','workers','guards','lancers','menders','support','air','advanced','firstWaveSec','waveSize','liveAtLaunch',
    'activeAtLaunch','damagedAtLaunch','cashAtLaunch','sorties','defences','retreats','focus','repairs','enemySec','dangerSec','enemyCoreSec','enemySamples',
    'crossSec','approachSec','fireSec','hitSec','lossSec','coreHitSec','contactForce','shots','heals','baseHits','train30','train60','money30','money60',
    'motionTicks','waitPct','maxWaitTicks','stuckPct','pairsPer100Ticks','firstIncomeSec','worker4Sec','depletedSec','retargetSec','loads','lostCargo',
    'workerWaitPct','workerMaxWait','workerStuckPct','workerIdlePct','workerPackedPct','idlePct','blockedPct','queuedPct','lowCash','lowPower',
    'economicRisk','meanWorkers','maxSilenceSec','kills','losses','gathered','produced','lackedScience','routeOneSeconds','routeTwoSeconds'];
const known=(key,value)=>Number.isFinite(value)&&(!key.endsWith('Sec')&&!['money30','money60','train30','train60','cashAtLaunch'].includes(key)||value>=0);
for(const p of pilots) {
    const game=gameByNumber.get(p.game);
    assert.equal(game.map,p.map);
    assert.equal(p.faction===0?game.unionAI:game.accordAI,p.level);
    assert.equal(game.winnerFaction===p.faction,p.won);
    assert.equal(game.swap===p.seat?0:1,p.faction);
    assert.equal(p.credits,1200+p.gathered-p.spent);
    p.opponent=identity.get(sideOf(p.game,1-p.seat)).level;
    p.pair=p.level===p.opponent?'same':'mixed';
}
const sides=[],pairs=[],curves=[];
function slice(scope,label,rows) {
    if(rows.length===0)return;
    const r={scope,label,sides:rows.length,won:count(rows,r=>r.won),ties:count(rows,r=>r.tied),route1:count(rows,r=>r.tech===1),
        route2:count(rows,r=>r.tech===2),noLaunch:count(rows,r=>r.firstWaveSec<0),neverAtBase:count(rows,r=>r.approachSec<0),
        noContact:count(rows,r=>r.fireSec<0),noScience:count(rows,r=>r.tech===0),
        seconds:mean(rows.map(r=>r.ticks/20)),contactBeforeOrders:count(rows,r=>r.fireSec>=0&&(r.firstWaveSec<0||r.fireSec<r.firstWaveSec))};
    for(const k of early)r[k]=mean(rows.map(row=>row[k]).filter(v=>known(k,v)));
    sides.push(r);
}
for(const group of ['mixed','same','all']) {
    const members=pilots.filter(p=>group==='all'||p.pair===group);
    for(const level of [2,3]){
        const entries=members.filter(p=>p.level===level);
        slice('level-'+group,level,entries);
        for(let faction=0;faction<=1;faction++){
            const factionRows=entries.filter(p=>p.faction===faction);
            const prefix=[group,level,faction].join('-');
            slice('faction',prefix,factionRows);
            for(let map=0;map<6;map++)slice('map-'+prefix,map,factionRows.filter(p=>p.map===map));
            for(let seat=0;seat<2;seat++)slice('seat-'+prefix,seat,factionRows.filter(p=>p.seat===seat));
            for(const won of [true,false])slice('outcome-'+prefix,won,factionRows.filter(p=>p.won===won&&!p.tied));
            if(group==='all'||!factionRows.length)continue;
            const membersByKey=new Set(factionRows.map(p=>sideOf(p.game,p.seat)));
            const phasesBySide=phases.filter(p=>membersByKey.has(sideOf(p.game,p.seat)));
            for(let tick=100;tick<=2400;tick+=100) {
                const period=phasesBySide.filter(r=>r.tick===tick);
                if(!period.length)continue;
                let row={group,level,faction,second:tick/20,alive:period.length,all:factionRows.length};
                for(const key of ['credits','gathered','spent','produced','kills','losses','miners','live','engaged','damaged','opponents','near','mineWaitTicks','waitTicks',
                    'overlapPairs','sorties','defences','blockedTicks'])row[key]=avg(period,key);
                curves.push(row);
            }
        }
    }
}
for(const g of games.filter(g=>g.swap===0)){
    const reverse=same.get(signature({...g,swap:1}));assert(reverse,'missing swap');
    for(const faction of [0,1]) {
        const a=identity.get(sideOf(g.game,faction)),b=identity.get(sideOf(reverse.game,1-faction));
        const pair={map:g.map,seed:g.seed,level:a.level,opponent:a.opponent,pair:a.pair,faction,wins:+a.won + +b.won,
            ties:+a.tied + +b.tied,leftGame:faction===0?g.game:reverse.game,rightGame:faction===0?reverse.game:g.game};
        const [left,right]=a.seat===0?[a,b]:[b,a];
        pair.seat0Win=+left.won;pair.seat1Win=+right.won;
        for(const k of early)pair[k]=known(k,left[k])&&known(k,right[k])?+(left[k]-right[k]).toFixed(3):null;
        pairs.push(pair);
    }
}
const directional=[];
for(const group of ['mixed','same','all'])for(const level of [2,3])for(const faction of [0,1]){
    const subset=pairs.filter(p=>(group==='all'||p.pair===group)&&p.level===level&&p.faction===faction);
    if(!subset.length)continue;
    const row={group,level,faction,seeds:subset.length,seat0Wins:count(subset,p=>p.seat0Win),seat1Wins:count(subset,p=>p.seat1Win),
        split:count(subset,p=>p.wins===1&&p.ties===0),bothWins:count(subset,p=>p.wins===2),bothLosses:count(subset,p=>p.wins===0&&p.ties===0)};
    for(const k of early)row[k]=avg(subset,k);
    directional.push(row);
}
save('groups',sides);
save('swap-left-minus-right',pairs);
save('swap-means',directional);
save('curves',curves);
const report={games:games.length,verified:games.filter(g=>g.verified).length,referenceMatches:matched,phases:phases.length,swapPairs:pairs.length,
    style:pilots[0].style,groups:sides.filter(r=>r.scope==='faction'&&!r.label.startsWith('all-')),
    notes:'Public AI games replayed with observers. Side reversal also changes the planner seed. Means omit unavailable times. The 5 s curves only include ongoing games.'};
fs.writeFileSync(path.join(dest,'summary.json'),JSON.stringify(report,null,2));
console.log('verified',report.verified,'historical matches',matched,'seat records',pilots.length);
for(const row of report.groups)console.log(row.label,'wins',row.won,'/',row.sides,'income 60',row.money60,'deployed',row.waveSize,'contact strength',row.contactForce);
