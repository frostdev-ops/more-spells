// Original greyscale masks for the spells in blocks/impacts.json.
// Rebuild from any directory with node tools/impact-textures.mjs (needs librsvg).
import { execFileSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'

let seed = 43923
const random = () => (seed = seed * 16807 % 2147483647) / 2147483647
const times = (n, f) => Array.from({length:n}, (_, i) => f(i)).join('')
const xy = (r, a) => [128+r*Math.cos(a),128+r*Math.sin(a)].join(',')
const line = (d, w, opacity=1) => `<path d="${d}" fill="none" stroke="white" stroke-width="${w}" opacity="${opacity}"/>`
const facet = (d, opacity=1) => `<path d="${d}" opacity="${opacity}"/>`
const rotate = (n, body) => `<g transform="rotate(${n} 128 128)">${body}</g>`
function write(name, body, size=256) {
  const input = `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="0 0 256 256">
  <defs>
    <filter id="aura" x="-25%" y="-25%" width="150%" height="150%" color-interpolation-filters="sRGB"><feGaussianBlur stdDeviation="3"/></filter>
    <g id="ink" fill="white" stroke-linejoin="round" stroke-linecap="round">${body}</g>
  </defs>
  <rect width="256" height="256" fill="black"/>
  <use href="#ink" filter="url(#aura)" opacity=".72"/><use href="#ink"/></svg>`
  const out = fileURLToPath(new URL('../vfx/impact-'+name+'.png', import.meta.url))
  execFileSync('rsvg-convert', ['--output', out], {input})
}

// Radiating, forked filaments with black gaps between them.
write('arc', times(11, i => {
  const a = (i + random() / 2) * Math.PI * 2/11
  const length = 60 + random() * 45
  let path = 'M' + xy(12, a), branches = ''
  for (let j = 1; j <= 10; j++) {
    const t = a + (random() - .5) * .21
    const r = 12 + length * j/10
    path += 'L' + xy(r, t)
    if (j === 3 || j === 6) {
      const sign = j === 6 ? 1 : -1
      branches += line('M' + xy(r,t) + 'L' + xy(r+7,t+sign*.2) + 'L' + xy(r+13,t+sign*.17) + 'L' + xy(r+26,t+sign*.34), .94, .8)
    }
  }
  return line(path,1.5+random())+branches
}), 512)

// Work from the wrist out. Separate finger bones and leave each knuckle open.
const digits = [
  [[90,150],[65,137],[49,108],[54,85]],
  [[98,120],[79,87],[68,60],[67,39]],
  [[123,111],[115,71],[111,42],[115,18]],
  [[145,114],[151,76],[158,50],[168,32]],
  [[165,131],[180,105],[193,89],[207,81]]
]
function bone(a,b,w) {
  const l=Math.hypot(b[0]-a[0],b[1]-a[1]), angle=Math.atan2(b[1]-a[1],b[0]-a[0])*180/Math.PI
  return `<g transform="translate(${a}) rotate(${angle}) scale(${(l-2)/40} ${w})">` +
    facet('M1 -4 Q5 -10 10 -5 Q20 -2 34 -6 Q42 -6 41 0 Q42 7 34 6 Q17 1 8 6 Q0 9 1 -4',.73) +
    line('M4 -4 Q16 -1 36 -4',2)+'</g>'
}
write('hand', facet('M101 228L84 137L120 97L164 117L156 162L140 237Z',.12) +
  digits.map((p,i) => bone([115+i*7,165], p[0],1.1)+p.slice(1).map((b,j)=>bone(p[j],b,1.08-j*.23)).join('')).join('') +
  facet('M103 237L110 169L124 172L118 220Z M140 240L129 177L145 169L146 219Z',.7) +
  times(3, i=>line(`M${57+i*14} 102 Q${58+i*24} 183 ${91+i*7} 217 T${83+i*7} 242`,1.4,.36)))

// A long tapered crystal with a refractive inner face.
write('ice',facet('M128 9L160 171L132 241L95 190Z',.21)+
  facet('M128 9L137 154L95 190Z',.85)+facet('M95 190L137 154L131 222Z',.42)+
  facet('M160 171L137 154L132 241Z',.83)+line('M128 9L160 171L132 241L95 190Z M95 190L137 154L160 171 M137 154L128 9',3),128)

// Pierced crescent tracery, highlights at eight points of the cast circle.
write('orbit',times(8,i=>rotate(45*i,
  line('M137 10 A118 118 0 0 1 204 38 M139 14 A114 114 0 0 1 185 29',1.1)+
  line('M138 23 Q173 41 197 48 M145 31 Q173 20 197 48',.85,.7)+
  facet('M128 4L132 21L128 36L124 21Z M123 12L115 29L120 17Z M133 12L141 29L136 17Z')+
  line('M126 27L119 18L128 10L137 18L130 27',1.4)+
  times(9,n=>rotate(8+n*3.6,line('M128 19V22',1,.68)))
)),512)

// A hand of silver light falling from above. The upright sprite stretches along its velocity.
write('shaft',times(42, i => {
  const x = 31 + random()*194
  const spread = 1 - Math.abs(x-128)/100
  return facet(`M${x} 10 L${x+1} 107 L${x+random()*8} 206 L${x-2} 247 L${x-3} 174 Z`,.04 + spread*.23)
})+facet('M128 10L145 161L128 241L111 167Z',.16)+
  line('M128 25V217',1.8,.9))

write('wing',facet('M124 128Q70 12 18 31Q19 96 61 119L106 135Q45 143 66 209Q113 209 124 137L128 220L132 137Q143 209 190 209Q211 143 150 135L195 119Q237 96 238 31Q186 12 132 128L128 93Z',.69)+
  line('M28 45Q93 63 122 132L78 183 M228 45Q163 63 134 132L178 183',4)+
  facet('M128 42L134 120L163 131L134 142L128 212L122 142L93 131L122 120Z'),128)

// A spectral figure with a hollow face and ribbons trailing toward the ground.
write('soul',facet('M119 245C84 204 134 198 82 152Q62 133 68 97Q67 52 108 35Q159 14 183 73Q209 147 134 175Q106 190 119 245Z',.34)+
  facet('M91 116Q67 51 123 38Q173 33 181 90L156 68L132 50L108 67Z M62 130Q95 158 101 201L77 172L41 118Z M197 116Q203 178 135 212L171 166Z',.75)+
  facet('M93 92L123 103Q109 128 93 92 M136 103L163 92Q149 128 136 103 M114 131L143 130L128 165Z')+
  line('M49 93Q59 27 122 23Q196 18 211 102 M136 196Q198 153 184 91',2,.7))
