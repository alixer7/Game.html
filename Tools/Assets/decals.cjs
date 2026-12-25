// Draws the car decal atlas (white on transparent) in Chromium. usage: node decals.cjs out.png font700.woff2 font800.woff2
// The rectangles must match Overcrest.Lab.CarModel.Decal*.
const { chromium } = require('playwright'); const fs = require('fs');
const [out, f7, f8] = process.argv.slice(2); const b64 = f => fs.readFileSync(f).toString('base64');
const mark = s => `<svg width="${s * 1.25}" height="${s}" viewBox="0 0 125 100"><path d="M0 100 L46 8 L70 8 L24 100Z" fill="#fff"/><path d="M62 100 L86 52 L110 100Z" fill="#fff" fill-opacity=".72"/><path d="M60 28 L76 28 L125 100 L101 100Z" fill="#fff"/></svg>`;
const logo = (n, s, e = '') => `<div class="l">${e}<b>${n}</b><span>${s}</span></div>`;
const digits = [...Array(10).keys()].map(d => `<div class="d">${d}</div>`).join('');
const html = `<style>
@font-face{font-family:S;font-weight:700;src:url(data:font/woff2;base64,${b64(f7)})}
@font-face{font-family:S;font-weight:800;src:url(data:font/woff2;base64,${b64(f8)})}
*{box-sizing:border-box}html,body{margin:0;background:transparent}body{width:1024px;height:512px;font-family:S;color:#fff;font-weight:800;position:relative}
.n{position:absolute;left:0;top:0;width:1024px;height:128px;display:flex;align-items:center;justify-content:center;gap:26px;letter-spacing:.09em;font-size:104px;line-height:128px}.n i{font-style:normal;transform:skewX(-9deg)}
.g{position:absolute;left:0;top:128px;width:1024px;height:128px;display:grid;grid-template-columns:repeat(4,256px);grid-template-rows:64px 64px}
.l{display:flex;align-items:center;justify-content:center;gap:9px;overflow:hidden;white-space:nowrap}.l b{font-size:46px;line-height:1;transform:skewX(-7deg);letter-spacing:.02em}.l span{font-size:14.5px;line-height:1.02;font-weight:700;width:58px;white-space:normal}
.ds{position:absolute;left:0;top:256px;width:1020px;height:192px;display:flex}.d{width:102px;height:192px;text-align:center;font-size:200px;line-height:186px;transform:scaleX(.84)}
.t{position:absolute;left:0;top:448px;width:1024px;height:64px;display:flex;align-items:center;gap:0}.t>div{width:128px;height:64px;display:flex;align-items:center;justify-content:center;overflow:hidden;font-size:17px;line-height:1.05;text-align:center;font-weight:700}
</style><div class="n">${mark(84)}<i>OVERCREST</i></div>
<div class="g">${logo('VELIQ', 'TYRE WORKS')}${logo('TARNO', 'RACING OIL')}${logo('ORUM', 'BRAKE SYSTEMS')}${logo('KIVARO', 'ENERGY')}${logo('SOLVANE', 'AUDIO')}${logo('HARROW', 'TIMING')}${logo('NIVALIS', 'OPTICS')}${logo('BRANTIC', 'FORGED WHEELS')}</div>
<div class="ds">${digits}</div>
<div class="t"><div style="background:#fff"></div><div><svg width="60" height="60" viewBox="0 0 60 60"><circle cx="30" cy="30" r="25" fill="none" stroke="#fff" stroke-width="5"/><circle cx="30" cy="30" r="12" fill="none" stroke="#fff" stroke-width="3"/></svg></div>
<div><svg width="110" height="50"><path d="M4 18h60V4l40 21-40 21V32H4z" fill="#fff"/></svg></div><div style="background:repeating-conic-gradient(#fff 0 25%,transparent 0 50%) 0 0/32px 32px"></div><div>LIFT<br>HERE</div><div>FUEL<br>98 RON</div><div>${mark(50)}</div><div>MIND<br>THE FLOOR</div></div>`;
(async () => { const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 1024, height: 512 } }); await p.setContent(html); await p.evaluate(() => document.fonts.ready); await p.waitForTimeout(200); await p.screenshot({ path: out, omitBackground: true }); await b.close(); })();
