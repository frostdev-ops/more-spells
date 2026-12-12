// Original plume, shock and corona sprites. Run with Node and ImageMagick.
// All channels are straight RGBA. Dark smoke needs real coverage even in the shadows.
import {execFileSync} from 'node:child_process'
import {fileURLToPath} from 'node:url'

const {abs, cos, sin, floor, exp, min, max, sqrt, hypot, pow, atan2, PI} = Math
const clamp = x => min(1, max(0,x))
const smooth = x => x*x*(3-2*x)
const ramp = (a,b,x) => smooth(clamp((x-a)/(b-a)))
const gauss = (x, w) => exp(-(x*x)/(w*w))
const mix = (a,b,t) => a+(b-a)*t
const mask = a => [1,1,1,a]
function sprite(name,n,shade) {
  const pixels = Buffer.alloc(n*n*4)
  let offset = 0
  for(let j=0; j<n; ++j) for(let i=0; i<n; ++i) {
    const x = (2*i+1)/n-1, y=(2*j+1)/n-1
    const rgba = shade(x,y,hypot(x,y),atan2(y,x))
    for(const c of rgba) pixels[offset++] = Math.round(255*clamp(c))
  }
  const out=fileURLToPath(new URL('../vfx/orbital-impact-'+name+'.png',import.meta.url))
  execFileSync('magick',['-size',n+'x'+n,'-depth','8','rgba:-','-strip','-define','png:exclude-chunk=date,time','PNG32:'+out],{input:pixels})
}

// Smooth, repeatable turbulence. Rotate the sampling grid between octaves.
let seed=72631
const random=()=>((seed=(Math.imul(1664525,seed)+1013904223)>>>0)/4294967296)
const lattice=Float32Array.from({length:65536},()=>2*random()-1)
const cell=(x,y)=>lattice[(x&255)|((y&255)<<8)]
function noise(x,y) {
  const i=floor(x), j=floor(y), u=smooth(x-i), v=smooth(y-j)
  return mix(mix(cell(i,j),cell(i+1,j),u),mix(cell(i,j+1),cell(i+1,j+1),u),v)
}
function turbulence(x,y,n=6) {
  let sum=0, a=.52
  for(let i=0; i<n; ++i) {
    sum+=a*noise(x,y)
    const u=x*1.65+y*1.25+15
    y=y*1.65-x*1.25-8
    x=u
    a*=.56
  }
  return sum
}

// A bank of overlapping rounded lobes. A distorted height field gives the cloud
// a lit rim, cool occlusion in the folds, and fine curls at the breaking edge.
const lobes = [[0,0,.59]]
for(let i=0; i<13; ++i) {
  const a=(i+.26*random())*PI*2/13, r=.43+.18*random()
  lobes.push([r*cos(a),r*sin(a),.74+.105*random()-r])
}
function cloud(x,y,r,hot) {
  if(r>=1) return [0,0,0,0]
  const ax=hot ? x+31 : x, ay=hot ? y-17 : y
  const dx=turbulence(5*ax,5*ay), dy=turbulence(5*ax+91,5*ay)
  const u=x+.26*dx, v=y+.26*dy, billow=turbulence(u*9,v*9)
  const thread=turbulence(u*26+2*billow,v*26+2*dy,4)
  let hull=-2
  for(const [cx,cy,radius] of lobes)
    hull=max(hull, radius-sqrt((u-cx)**2+(v-cy)**2))
  const h=hull+.09*billow+.03*thread
  const opacity=ramp(-.068,.108,h)*ramp(1,.8,r)
  const edge=gauss(h-.06,.115)
  if(hot) {
    const fire=.52+.25*(1-r)+.68*billow+.28*thread+.24*dx+.19*edge
    const cracks=gauss(billow+thread*.4-.08,.087)
    return [1,.30+.63*fire+.16*cracks,.04+.83*pow(clamp(fire),3)+.09*cracks,
            opacity*clamp(.05+fire*.82+.23*cracks)]
  }
  const light=.42-.17*v+.21*edge+.32*billow+.25*dx+.18*thread
  return [light+.12*edge,light+.035*edge,light,opacity]
}
sprite('billow',256,(x,y,r)=>cloud(x,y,r,false))
sprite('plasma',256,(x,y,r)=>cloud(x,y,r,true))

// A hot sphere with a serrated corona. The rays have gaps between them.
sprite('nova',512,(x,y,r,a)=>{
  const dx=cos(a),dy=sin(a)
  const m=turbulence(6*x,6*y)
  const corona=r+.085*m+.038*noise(24*dx,24*dy)
  const ray=pow(clamp(.55+.58*noise(52*dx,52*dy)+.21*noise(91*dx,91*dy)),5)
  const strength=.92*ramp(.36,.175,corona)+.59*gauss(corona-.313,.055)+
    .29*gauss(r,.49)+.65*ray*gauss(r-.33,.33)
  return [1,1-.34*ramp(.12,.5,r),1-.75*ramp(.11,.46,r),strength*ramp(1,.69,r)]
})

// An irregular compression front with a broken crest, trailing ripples and
// spidery branching hot seams inside the rim.
sprite('wave',512,(x,y,r,a)=>{
  if(r>1 || r<.33) return mask(0)
  const coarse=turbulence(x*8,y*8), fine=turbulence(x*39,y*39,4)
  const d=r-.89+.074*coarse+.024*fine
  const twist=sin(34*a+14*coarse+4*fine)
  const crest=gauss(d,.014)+.46*gauss(d,.07)
  const inner=.52*gauss(d+.073+.03*fine,.019)*clamp(.55+coarse+fine)
  const seam=.58*gauss(twist,.22)*ramp(.43,.77,r)*ramp(.93,.76,r)
  return mask((crest+inner+seam)*ramp(1,.95,r))
})

// Interlocking arcs and split diamonds in a shallow band around the rising cap.
sprite('annulus',512,(x,y,r,a)=>{
  if(r>1 || r<.54) return mask(0)
  const arc=cos(a*12), gate=ramp(.98,.74,arc)
  const d=abs(r-.81)+abs(sin(a*6))*.30
  const arcs=gate*(.95*gauss(r-.86,.007)+.45*gauss(r-.88,.005)+
    .54*gauss(r-.76-.033*cos(24*a),.008)+.36*gauss(r-.77+.022*cos(24*a),.006))
  const seal=gauss(d-.127,.013)+.87*gauss(d,.057)
  const rays=pow(abs(cos(60*a)),22)*gauss(r-.91,.039)
  return mask(arcs+seal+.6*rays+.16*gauss(r-.85,.061))
})

// Long (+y) velocity-aligned coal with a curved wake and a hot, compact head.
sprite('coal',128,(x,y,r)=>{
  const d=y+.59
  const head=hypot(x+.08*sin(14*y),d*1.35)
  const tail=x+.10*sin(6*y+.45)*(y+.66)+.05*noise(3*x,y*26)
  const wake=gauss(tail,max(.025,.15-.074*y))*ramp(-.64,-.52,y)*ramp(1,-.52,y)
  return [1,.47+.51*gauss(head,.33),.17+.72*gauss(head,.21),
    ramp(.31,.21,head)+.34*gauss(head,.5)+wake]
})
