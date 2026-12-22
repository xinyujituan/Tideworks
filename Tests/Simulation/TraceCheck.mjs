import fs from 'node:fs';
import assert from 'node:assert/strict';
import vm from 'node:vm';

// Verify only our generated report data and its control logic. This is not a
// browser, a capture of the UI, or an assertion about text and colour rendering.
const html=fs.readFileSync(process.argv[2],'utf8');
const payload=html.match(/<script id="data" type="application\/json">([\s\S]*?)<\/script>/)[1];
const game=JSON.parse(payload);
const body=html.match(/<script>\s*'use strict';([\s\S]*?)<\/script>/)[1];
assert.equal(game.tiles.length,game.w*game.h);
let snapshots=0,entities=0,visibleEnemies=0,ordered=0;
for(let side=0;side<game.seats.length;side++){
    const frames=game.snapshots[side];
    assert.equal(frames.at(0).tick,0);assert.equal(frames.at(-1).tick,game.ticks);
    let prior=-1;
    for(const f of frames){
        assert(f.tick>prior);prior=f.tick;
        const fog=new Uint8Array(game.w*game.h);
        let at=0;
        for(const run of f.fog){
            assert((run>>2)>0&&(run&3)<3);
            fog.fill(run&3,at,at+(run>>2));at+=run>>2;
        }
        assert.equal(at,fog.length);assert.equal(f.actors.length%8,0);snapshots++;
        let lastId=0;
        for(let i=0;i<f.actors.length;i+=8){
            const [id,owner,kind,x,z,size,hp,progress]=f.actors.slice(i,i+8);
            assert(id>lastId&&size>0&&hp>=0&&hp<=100&&progress>=0&&progress<=100);
            lastId=id;
            const cell=((z+64)>>7)*game.w+((x+64)>>7);
            if(owner>=0&&game.seats[owner].team!==game.seats[side].team){
                assert.equal(fog[cell],2,'unseen enemy at '+f.tick+' player '+side+' actor '+id);
                visibleEnemies++;
            }
            if(owner<0)assert(kind===1&&fog[cell]>0);
            entities++;
        }
    }
}
const noop=()=>{};
let draws=0;
const context={fillRect(){draws++;},beginPath:noop,moveTo:noop,lineTo:noop,closePath:noop,arc:noop,rect:noop,fill:noop,stroke:noop};
class Node {
    constructor(){this.children=[];this.offsetTop=0;this.width=800;this.height=800;this.textContent='';this.value=0;}
    append(...nodes){this.children.push(...nodes);}
    replaceChildren(...nodes){this.children=nodes;}
    setAttribute(k,v){this[k]=v;}
    removeAttribute(k){delete this[k];}
    getContext(){return context;}
}
const nodes=new Map(Array.from(html.matchAll(/\bid="([-a-zA-Z]+)"/g),m=>[m[1],new Node()]));
const get=id=>{assert(nodes.has(id),'missing '+id);return nodes.get(id);};
get('data').textContent=payload;
vm.runInNewContext("'use strict';"+body,{document:{getElementById:get,createElement:()=>new Node()}},{timeout:5000});
for(let side=0;side<game.seats.length;side++){
    get('seat').value=side;get('seat').onchange();
    const actions=game.commands.filter(c=>c.seat===side);
    const buttons=get('orders').children;assert.equal(actions.length,buttons.length);
    for(let k=0;k<buttons.length;k+=Math.max(1,Math.floor(buttons.length/25))){
        buttons[k].onclick();
        assert.equal(+get('cursor').value,actions[k].tick);
        assert.equal(get('reason').textContent,actions[k].text);
        if(k+1<actions.length){
            get('next').onclick();assert.equal(+get('cursor').value,actions[k+1].tick);
            get('prev').onclick();assert.equal(+get('cursor').value,actions[k].tick);
        }
        ordered++;
    }
    get('cursor').value=0;get('cursor').oninput();
    if(!get('change').disabled){get('change').onclick();assert(+get('cursor').value>0);}
    get('cursor').value=game.ticks;get('cursor').oninput();
    assert.equal(get('next').disabled,true);
}
assert(draws>0&&visibleEnemies>0&&ordered>0);
console.log(JSON.stringify({seats:game.seats.length,commands:game.commands.length,changes:game.changes.length,snapshots,entities,visibleEnemies,ordered,hash:game.hash,
    scope:'Offline data, visibility, timeline, seat and action logic. No browser or game rendering.'}));
