// Draws the sign atlas in Chromium. usage: node signs.cjs out.png font700.woff2 font800.woff2
// The rectangles must match Overcrest.Core.Signs.
const { chromium } = require('playwright'); const fs = require('fs');
const [out, f7, f8] = process.argv.slice(2); const b64 = f => fs.readFileSync(f).toString('base64');
const mark = (s, c1, c2) => `<svg width="${s * 1.25}" height="${s}" viewBox="0 0 125 100"><path d="M0 100 L46 8 L70 8 L24 100Z" fill="${c1}"/><path d="M62 100 L86 52 L110 100Z" fill="${c2}"/><path d="M60 28 L76 28 L125 100 L101 100Z" fill="${c1}"/></svg>`;
const banner = (bg, fg, name, sub, extra = '') => `<div class="b" style="background:${bg};color:${fg}">${extra}<span class="n">${name}</span><span class="s">${sub}</span></div>`;
const sign = inner => `<div class="q"><svg width="256" height="256" viewBox="0 0 256 256">${inner}</svg></div>`;
const W = '#fff';
const html = `<style>
@font-face{font-family:S;font-weight:700;src:url(data:font/woff2;base64,${b64(f7)})}
@font-face{font-family:S;font-weight:800;src:url(data:font/woff2;base64,${b64(f8)})}
*{box-sizing:border-box}body{margin:0;width:2048px;height:1024px;background:#000;font-family:S;color:#fff;font-weight:800}
.r{display:flex;height:128px;overflow:hidden}.w{width:1024px;height:128px;display:flex;align-items:center;justify-content:center;gap:26px;background:#050608;letter-spacing:.09em}
.w i{font-size:104px;line-height:128px;transform:skewX(-9deg);font-style:normal}
.b{width:512px;height:128px;display:flex;align-items:center;justify-content:center;gap:16px;position:relative;overflow:hidden}.b .n{font-size:86px;line-height:1;letter-spacing:.02em;transform:skewX(-7deg)}.b .s{font-size:27px;line-height:1.02;font-weight:700;letter-spacing:.12em;max-width:120px}
.q{width:256px;height:256px;background:#04050a}</style>
<div class="r"><div class="w">${mark(84, '#fff', '#8fe9f2')}<i>OVERCREST</i></div>
<div class="w" style="background:#050608"><div style="width:190px;height:96px;background:repeating-conic-gradient(#fff 0 25%,#0a0b0d 0 50%) 0 0/48px 48px"></div><i>FINISH</i><div style="width:190px;height:96px;background:repeating-conic-gradient(#fff 0 25%,#0a0b0d 0 50%) 0 0/48px 48px"></div></div></div>
<div class="r"><div class="w"><svg width="150" height="90"><path d="M0 0h40l40 45-40 45H0l40-45zM60 0h40l40 45-40 45H60l40-45z" fill="#fff"/></svg><i style="font-size:92px">CHECKPOINT</i><svg width="150" height="90"><path d="M150 0h-40l-40 45 40 45h40l-40-45zM90 0H50L10 45l40 45h40L50 45z" fill="#fff"/></svg></div>
<div class="w"><i style="font-size:92px">FIND THE LINE</i></div></div>
<div class="r" style="height:256px">
${sign(`<path d="M52 22h74l78 106-78 106H52l78-106z" fill="${W}"/>`)}
${sign(`<path d="M70 226V108a62 62 0 0 1 124 0v44h34l-54 64-54-64h34v-44a22 22 0 0 0-44 0v118z" fill="${W}"/>`)}
${sign(`<text x="128" y="176" text-anchor="middle" font-size="142" font-weight="800" fill="#fff">100</text><path d="M40 214h176" stroke="#fff" stroke-width="16"/>`)}
${sign(`<text x="128" y="176" text-anchor="middle" font-size="156" font-weight="800" fill="#fff">50</text><path d="M84 214h88" stroke="#fff" stroke-width="16"/>`)}
${sign(`<path d="M20 196h112l40-64 22 14-46 76H20z" fill="#fff"/><path d="M150 96q34-52 78-34" stroke="#fff" stroke-width="16" fill="none" stroke-dasharray="26 14"/>`)}
${sign(`<path d="M16 170h84v30H16zM156 170h84v30h-84z" fill="#fff"/><path d="M84 132q44-66 88 0" stroke="#fff" stroke-width="16" fill="none"/><path d="M156 112l26 34 8-40z" fill="#fff"/>`)}
${sign(`<path d="M20 214h160M96 206a64 64 0 1 1 62 4" stroke="#fff" stroke-width="24" fill="none"/><path d="M150 236l54-22-46-34z" fill="#fff"/>`)}
${sign(`<circle cx="128" cy="128" r="78" stroke="#fff" stroke-width="22" fill="none"/><path d="M128 74v62" stroke="#fff" stroke-width="24"/><path d="M48 216L208 40" stroke="#fff" stroke-width="20"/>`)}
</div>
<div class="r">
${banner('#0e1a2b', '#fff', 'VELIQ', 'TYRE WORKS', '<div style="width:74px;height:74px;border-radius:50%;border:15px solid #ffd21f"></div>')}
${banner('#f2f4f5', '#d3122b', 'TARNO', 'RACING OIL', '<div style="width:60px;height:78px;background:#d3122b;clip-path:polygon(50% 0,100% 62%,78% 100%,22% 100%,0 62%)"></div>')}
${banner('#ff6a1a', '#101215', 'ORUM', 'BRAKE SYSTEMS')}
${banner('#0b5d4e', '#d9fff2', 'KIVARO', 'ENERGY', '<svg width="50" height="84"><path d="M34 0L4 48h20L16 84 48 32H26z" fill="#b7ff3c"/></svg>')}
</div><div class="r">
${banner('#1c1030', '#ff5fd0', 'SOLVANE', 'AUDIO')}
${banner('#e9e6dc', '#15324b', 'HARROW', 'TIMING')}
${banner('#0a0c10', '#7ce7ff', 'NIVALIS', 'OPTICS')}
${banner('#c9101c', '#fff', 'BRANTIC', 'FORGED WHEELS')}
</div><canvas id="c" width="2048" height="256" style="display:block"></canvas>
<script>const g=c.getContext('2d');let s=9;const r=()=>(s=(s*16807)%2147483647)/2147483647;g.fillStyle='#0b0d12';g.fillRect(0,0,2048,256);
const pal=['#e9edf0','#e9edf0','#d7282f','#1f6fd0','#f2b51d','#1b1e25','#30343d','#18a57a','#ef7a2a','#7b8794','#c9ced4','#22a7c9'],skin=['#f0c6a2','#d9a077','#a86f48','#6e452b','#f3d3b5'];
for(let row=0;row<4;row++){const y=40+row*58;for(let x=-10;x<2060;x+=30+r()*7){const px=x+r()*6,py=y+r()*12-6,h=r();g.fillStyle=pal[Math.floor(r()*pal.length)];g.beginPath();g.roundRect(px-13,py+12,26,60,9);g.fill();if(h>.7){g.save();g.translate(px,py+18);g.rotate(r()*1-.5);g.fillRect(-16,-34,7,36);g.fillRect(9,-34,7,36);g.restore()}g.fillStyle=skin[Math.floor(r()*skin.length)];g.beginPath();g.arc(px,py+2,10,0,7);g.fill();g.fillStyle=h>.5?pal[Math.floor(r()*pal.length)]:'#241a14';g.beginPath();g.arc(px,py-1,10.5,3.1,6.3);g.fill()}
g.fillStyle='rgba(8,10,14,.72)';g.fillRect(0,y+38,2048,8)}</script>`;
(async () => { const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 2048, height: 1024 } }); await p.setContent(html); await p.evaluate(() => document.fonts.ready); await p.waitForTimeout(200); await p.screenshot({ path: out }); await b.close(); })();
