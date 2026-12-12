// Original masks for the conjuration and transmutation spells. Run with node tools/field-art.mjs.
// Requires librsvg's rsvg-convert. Black is transparent in Kiln's additive blend.
import {execFileSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const draw = (name, side, body) => {
  const file = fileURLToPath(new URL('../vfx/field-' + name + '.png', import.meta.url));
  const input = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="-256 -256 512 512" width="${side}" height="${side}">
    <rect x="-256" y="-256" width="512" height="512" fill="black"/>
    <g fill="none" stroke="white" stroke-linecap="round" stroke-linejoin="round">${body}</g></svg>`;
  execFileSync('rsvg-convert', ['-o', file], {input});
};
let seed = 4417;
const random = () => ((seed = Math.imul(seed, 1664525) + 1013904223) >>> 0) / 0x100000000;
const repeat = (n, fn) => Array.from({length:n}, (_,i)=>fn(i)).join('');
const point = (a,r) => [Math.cos(a)*r, Math.sin(a)*r].map(v=>v.toFixed(2)).join(' ');
const path = (d,w=4,o=1) => `<path d="${d}" opacity="${o}" stroke-width="${w}"/>`;
const round = (r,w=4,o=1) => `<circle r="${r}" stroke-width="${w}" opacity="${o}"/>`;
const turn = (a,body) => `<g transform="rotate(${a})">${body}</g>`;
const dot = (p,r) => `<circle cx="${p.split(' ')[0]}" cy="${p.split(' ')[1]}" r="${r}" fill="white"/>`;

// A tensioned, slightly irregular orb web with drooping strands and beads of dew.
const rays = 15;
const step = 2*Math.PI/rays;
const spoke = Array.from({length:rays},(_,i)=>step*(i+random()*.32));
const shells = [24,53,88,128,168,208,242].map(r => spoke.map(()=>r-6*random()));
draw('silk',512,repeat(rays,i=>{
  const a=spoke[i], j=(i+1)%rays, b=spoke[j]+(j===0?2*Math.PI:0);
  return path('M0 0 L'+point(a,248),3.3,.94) + repeat(shells.length,k=>{
    const row=shells[k],r=row[i],deflect=(a+b)/2;
    const d='M'+point(a,r)+' Q'+point(deflect,r*(.76+random()*.1))+' '+point(b,row[j]);
    return path(d,2.6,.8)+path(d,7,.12)+(random()>.68?dot(point(a,r),2.6):'');
  });
}));

// Climbing brambles: illuminated veins, recurved barbs, paired leaf tips.
draw('briar',256,`<path fill="#b4b4b4" d="M-41 207 C-202 16 53 57 3 -207 C111 -9 -104 31 5 200Z"/>
<path fill="white" d="M-20 170 Q-120 7 12 -83 Q-67 67 -20 170 M-55 93 Q-206 33 -167 -93 Q-133 6 -53 20 M-40 83 Q118 106 135 -89 Q163 125 -14 135"/>
<path fill="#cfcfcf" d="M11 -72 Q110 -102 106 -198 Q143 -78 20 -27 M-59 12 Q-66 -104 -129 -155 Q-3 -125 -3 -48"/>
<path fill="#eee" d="M-79 42 L-217 -27 L-120 76 M26 100 L149 8 L66 65 M-12 -61 L-47 -224 L2 -128"/>
`+path('M-115 174 Q-199 104 -191 44 M59 197 Q173 150 172 49',7,.65));

// An astrolabe with a broken outer track and a crescent behind its hands.
draw('dial',512,round(238,3)+round(208,2,.74)+round(198,4,.36)+round(71,2,.5)+
  repeat(60,i=>turn(i*6,path('M0 -232 V'+(i%5?-223:-205),i%5?2.7:5)))+
  repeat(12,i=>turn(i*30,path('M0 -187 l-5 9 5 10 5 -10 Z',2.9)))+
  path('M-104 -63 A118 118 0 1 0 88 93 A133 133 0 0 1 -104 -63Z',3,.6)+
  path('M-8 12 L-8 -115 L0 -152 L8 -115 L8 12Z M-8 -6 L87 40 L108 64 L78 56 L-16 8Z',5)+round(18,6));

// A broken plate of rock. Each of the primary faults forks before the edge.
draw('fracture',512,repeat(14,i=>{
  let a=(i+random()*.65)*Math.PI/7,prev=point(a,16+random()*16);
  return repeat(8,k=>{
    a+=(random()-.5)*.26;
    const r=40+k*28,cur=point(a,r),segment='M'+prev+' L'+cur;
    prev=cur;
    const b=a+(random()>.5?1:-1)*.17;
    return path(segment,16-k,0.19)+path(segment,7-.53*k,.94)+
      (k%3===1?path('M'+cur+' L'+point(b,r+9)+' '+point(b+.06,r+24),2.7,.71):'');
  });
}));

draw('plume',128,`<path fill="#c5c5c5" d="M-131 158 Q-157 75 -94 -22 L-83 23 L-65 -63 Q-15 -167 165 -215 L151 -144 L87 -83 L139 -105 Q141 -47 83 -6 L20 0 L65 15 L-20 62 L-51 60 L-39 76 Z"/>`+
  path('M-179 210 Q-76 38 135 -184',12)+path('M-118 130 Q-30 60 30 56 M-73 62 Q3 -3 78 -25 M-41 17 Q-24 -85 29 -126 M23 -54 L101 -114',6));
draw('gale',256,path('M-214 30 Q-105 -46 26 -47 C186 -48 179 -173 99 -169 Q39 -165 63 -112',14)+
  path('M-197 91 C-112 8 85 63 198 -59',9)+path('M-134 128 Q-51 81 61 87 C138 96 126 190 60 171 Q39 164 46 137',12)+
  path('M-193 -52 Q-139 -89 -51 -93 M-194 -26 Q-137 -70 -12 -76',5,.72));

// Fire through silver branches at the wolf call. Four claws over a single pad.
draw('pack',256,round(224,5)+round(204,2,.55)+repeat(8,i=>turn(45*i,path('M-13 -223 L0 -243 L13 -223',5)))+
  `<path fill="white" d="M-120 95 Q-136 77 -84 43 Q-57 12 -47 -14 Q0 -56 44 -12 Q49 20 94 50 Q132 86 114 106 Q97 133 36 110 Q2 99 -48 115 Q-101 139 -120 95Z"/>`+
  repeat(4,i=>turn((i-1.5)*38,`<ellipse cy="-107" rx="25" ry="41" fill="white"/><path d="M-11 -154 L3 -186 L7 -154 Z" fill="white"/>`)));
draw('fruit',128,`<path fill="white" d="M0 -30 Q-150 3 -152 -185 Q-13 -180 0 -30 M6 -52 Q31 -204 196 -191 Q154 -68 6 -52"/>`+
  path('M-31 7 Q-154 -81 -166 51 Q-156 186 -29 148 Q54 217 129 106 Q183 -21 59 -20 Q5 -5 -31 7Z',21)+
  path('M-107 63 Q-117 -4 -56 16 M29 48 Q48 20 82 36',17));
