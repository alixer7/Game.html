// Builds the signed distance field atlas for all text and icons. usage: node font.cjs outDir font600.woff2 font800.woff2
// Writes Font.png (white, distance in alpha free 8 bit grey) and Font.txt (metrics read by Overcrest.Core.FontAtlas).
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path');
const [out, f6, f8] = process.argv.slice(2); const b64 = f => fs.readFileSync(f).toString('base64');
const chars = [...Array(95).keys()].map(i => String.fromCharCode(32 + i)).join('') + '×–—·°±’“”…→←↑↓é';
// icons on a 24 x 24 grid; s: stroke width, otherwise filled
const icons = {
  restart: ['M12 4.2a7.8 7.8 0 1 0 7.7 6.4', 2.7, 'M20.9 2.2v8.2h-8.2z'], pause: ['M6 4h4.4v16H6zM13.6 4H18v16h-4.4z'], play: ['M6 3.2v17.6L21 12z'], back: ['M15.5 4.5L8 12l7.5 7.5', 3.2], next: ['M8.5 4.5L16 12l-7.5 7.5', 3.2],
  gear: ['M10.3 2h3.4l.55 2.9 1.9.8 2.45-1.65 2.4 2.4-1.65 2.45.8 1.9 2.85.5v3.4l-2.85.55-.8 1.9L21 19.6 18.6 22l-2.45-1.65-1.9.8-.55 2.85h-3.4l-.55-2.85-1.9-.8L5.4 22 3 19.6l1.65-2.45-.8-1.9L1 14.7v-3.4l2.85-.5.8-1.9L3 6.45l2.4-2.4L7.85 5.7l1.9-.8zM12 8.7a4.3 4.3 0 1 0 0 8.6 4.3 4.3 0 0 0 0-8.6z'],
  home: ['M3 3h7.6v7.6H3zM13.4 3H21v7.6h-7.6zM3 13.4h7.6V21H3zM13.4 13.4H21V21h-7.6z'], flag: ['M5 2.5h2.6v19H5zM9 4h11.5l-3.4 4.5 3.4 4.5H9z'], ghost: ['M12 2.2c-4.6 0-7.8 3.4-7.8 7.9V21.6l2.6-2 2.6 2 2.6-2 2.6 2 2.6-2 2.6 2V10.1c0-4.5-3.2-7.9-7.8-7.9zM9.2 8.4a1.7 1.9 0 1 1 0 3.8 1.7 1.9 0 0 1 0-3.8zM14.8 8.4a1.7 1.9 0 1 1 0 3.8 1.7 1.9 0 0 1 0-3.8z'],
  camera: ['M2.5 7h4.2l1.7-2.6h7.2L17.3 7h4.2v12.4h-19zM12 9.1a4 4 0 1 0 0 8 4 4 0 0 0 0-8z'], speaker: ['M3 9h4.2L12.6 4v16L7.2 15H3z', 0, '', 'M16 8.4a5 5 0 0 1 0 7.2M18.7 5.6a9 9 0 0 1 0 12.8', 2.1], music: ['M9 4.6L20 2.4v13.4a3.3 3.3 0 1 1-2.6-3.2V7.4l-5.8 1.2v9.5A3.3 3.3 0 1 1 9 14.9z'],
  wheel: ['M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20zM12 4.9a7.1 7.1 0 0 1 6.8 5.1H15a3.3 3.3 0 0 0-6 0H5.200A7.1 7.1 0 0 1 12 4.9zM5 13h3.900a3.400 3.400 0 0 0 1.800 2.200v3.700A7.100 7.100 0 0 1 5 13zM13.300 18.900v-3.700a3.400 3.400 0 0 0 1.800-2.200H19a7.100 7.100 0 0 1-5.700 5.900z'],
  car: ['M6.300 5h11.400l2.500 5.200c1 .5 1.600 1.300 1.600 2.500V19h-3.600v-2H5.800v2H2.200v-6.300c0-1.200.6-2 1.600-2.500zM8 7.300l-1.300 2.900h10.600L16 7.300zM6.400 12.300a1.300 1.300 0 1 0 0 2.600 1.300 1.300 0 0 0 0-2.600zM17.600 12.300a1.300 1.300 0 1 0 0 2.600 1.300 1.300 0 0 0 0-2.600z'],
  check: ['M4 12.600l5.400 5.400L20.500 6.500', 3.4], close: ['M5 5l14 14M19 5L5 19', 3.2], lock: ['M7 10V7.500a5 5 0 0 1 10 0V10', 2.5, 'M4.500 10h15v11.500h-15z'], medal: ['M12 7.200a7.400 7.400 0 1 0 0 14.800 7.400 7.400 0 0 0 0-14.800zM12 9.800l1.500 3 3.300.5-2.400 2.300.6 3.300-3-1.600-3 1.600.6-3.300-2.400-2.300 3.300-.5zM5.500 1.500h4.300l2.200 4-3.300.8zM18.500 1.500h-4.300l-2.200 4 3.300.8z'],
  trophy: ['M6.500 2.500h11V4h4v3.200c0 2.700-1.800 4.600-4.300 4.900-.8 1.600-2.200 2.800-3.900 3.200v2.800h4v3.400H6.700v-3.400h4v-2.800c-1.700-.4-3.100-1.600-3.900-3.200C4.300 11.800 2.500 9.900 2.500 7.200V4h4zM4.700 6.200v1c0 1.200.6 2.100 1.700 2.500V6.200zM17.600 9.700c1.100-.4 1.700-1.300 1.700-2.500v-1h-1.700z'],
  clock: ['M12 3.200a8.800 8.800 0 1 0 0 17.600 8.800 8.800 0 0 0 0-17.600z', 2.6, '', 'M12 7.200V12l3.200 2.600', 2.400], left: ['M15.500 3.500v17L4 12z', 0, '', 'M15.500 3.500v17L4 12z', 1.6], right: ['M8.500 3.500v17L20 12z', 0, '', 'M8.500 3.500v17L20 12z', 1.6],
  brake: ['M4.500 5h15v9.500h-15z', 0, '', 'M8 14.500v5.500M12 14.500v5.500M16 14.500v5.500', 2.4], gas: ['M4 13.500L12 5.500l8 8M4 20.500l8-8 8 8', 3.2], tilt: ['M7.300 3.600l12.200 5-4.800 11.800-12.200-5z', 2.3, '', 'M20.500 13.500a10 10 0 0 1-3.300 6.300M3.500 10.500a10 10 0 0 1 2-4.700', 2],
  star: ['M12 1.800l3.100 6.600 7.200.9-5.300 4.900 1.400 7.100L12 17.800l-6.400 3.500L7 14.200 1.700 9.300l7.200-.9z'], bolt: ['M14.500 1.500L4 13.500h6.500L9 22.500l11-13h-6.800z'], sliders: ['M3 7h8M17 7h4M3 17h4M13 17h8', 2.4, 'M11.500 3.800h3.600v6.400h-3.600zM7.500 13.800h3.600v6.400H7.500z'], info: ['M12 3.200a8.800 8.800 0 1 0 0 17.600 8.800 8.800 0 0 0 0-17.600z', 2.5, 'M10.600 10.600h2.800v6.300h-2.800zM10.600 6.800h2.800v2.500h-2.800z'],
  slide: ['M7 7l-5 5 5 5M17 7l5 5-5 5', 2.6, 'M12 8.200a3.800 3.800 0 1 0 0 7.600 3.800 3.800 0 0 0 0-7.600z'], mark: ['M1.500 20.500L9.600 3.500h4.300L5.800 20.500zM12.200 9h2.900l8 11.500h-4.300zM12.300 20.500l3-6.700 4 6.700z'], road: ['M8.200 3h2.300L7.400 21H2.500zM13.500 3h2.300l5.700 18h-4.900zM11.200 4h1.600v3.300h-1.600zM11 10h2v4h-2zM10.800 17h2.400v4h-2.400z'], up: ['M4.500 15.500L12 8l7.500 7.500', 3.2], down: ['M4.500 8.500L12 16l7.500-7.500', 3.2],
  dot: ['M12 4a8 8 0 1 0 0 16 8 8 0 0 0 0-16z'], vibrate: ['M8 4h8v16H8z', 2.2, '', 'M4.500 8v8M1.500 10v4M19.500 8v8M22.500 10v4', 2]
};
const page = ({ chars, icons }) => {
  const W = 1024, H = 1024, K = 4, faces = [{ n: 'text', w: 600, em: 46, sp: 6, set: chars }, { n: 'bold', w: 800, em: 60, sp: 7, set: chars }, { n: 'digits', w: 800, em: 128, sp: 12, set: '0123456789:.+-–' }];
  const atlas = new Uint8Array(W * H), text = []; let x = 1, y = 1, row = 0;
  const cv = document.createElement('canvas'); cv.width = cv.height = 1400; const g = cv.getContext('2d', { willReadFrequently: true });
  const INF = 1e12;
  function edt1(f, n) { const d = new Float64Array(n), v = new Int32Array(n), z = new Float64Array(n + 1); let k = 0; v[0] = 0; z[0] = -INF; z[1] = INF; for (let q = 1; q < n; q++) { let s; do { s = ((f[q] + q * q) - (f[v[k]] + v[k] * v[k])) / (2 * q - 2 * v[k]); } while (s <= z[k] && --k > -1); k++; v[k] = q; z[k] = s; z[k + 1] = INF; } k = 0; for (let q = 0; q < n; q++) { while (z[k + 1] < q) k++; d[q] = (q - v[k]) * (q - v[k]) + f[v[k]]; } return d; }
  function edt(m, w, h) { const o = new Float64Array(w * h); for (let i = 0; i < w; i++) { const c = new Float64Array(h); for (let j = 0; j < h; j++) c[j] = m[j * w + i] ? 0 : INF; const d = edt1(c, h); for (let j = 0; j < h; j++) o[j * w + i] = d[j]; } for (let j = 0; j < h; j++) { const d = edt1(o.subarray(j * w, j * w + w), w); o.set(d, j * w); } return o; }
  // draws with draw(g) into a w x h box of atlas pixels and stores the field, returns its place
  function put(w, h, sp, draw) {
    if (x + w + 1 > W) { x = 1; y += row + 1; row = 0; } if (y + h + 1 > H) throw new Error('atlas full'); g.setTransform(1, 0, 0, 1, 0, 0); g.clearRect(0, 0, w * K, h * K); g.fillStyle = g.strokeStyle = '#fff'; draw(g);
    const px = g.getImageData(0, 0, w * K, h * K).data, n = w * K * h * K, inside = new Uint8Array(n), outside = new Uint8Array(n); for (let i = 0; i < n; i++) { inside[i] = px[i * 4 + 3] > 127 ? 1 : 0; outside[i] = 1 - inside[i]; }
    const di = edt(outside, w * K, h * K), dout = edt(inside, w * K, h * K), D = (a, b) => { const i = b * w * K + a; return (inside[i] ? Math.sqrt(di[i]) - 0.5 : 0.5 - Math.sqrt(dout[i])) / K; };
    for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) { const a = i * K + K / 2, b = j * K + K / 2, d = (D(a, b) + D(a - 1, b) + D(a, b - 1) + D(a - 1, b - 1)) / 4; atlas[(y + j) * W + x + i] = Math.max(0, Math.min(255, Math.round((0.5 + d / (2 * sp)) * 255))); }
    const r = [x, y, w, h]; x += w + 1; row = Math.max(row, h); return r;
  }
  text.push(`atlas ${W} ${H}`);
  for (const f of faces) {
    g.setTransform(1, 0, 0, 1, 0, 0); g.font = `${f.w} ${f.em * K}px S`; const m0 = g.measureText('H'); text.push(`face ${f.n} ${f.em} ${f.sp} ${(m0.actualBoundingBoxAscent / K / f.em).toFixed(4)}`); const adv = {};
    for (const c of f.set) {
      g.setTransform(1, 0, 0, 1, 0, 0); g.font = `${f.w} ${f.em * K}px S`; const m = g.measureText(c); adv[c] = m.width; const l = Math.ceil(m.actualBoundingBoxLeft / K) + f.sp, r = Math.ceil(m.actualBoundingBoxRight / K) + f.sp, a = Math.ceil(m.actualBoundingBoxAscent / K) + f.sp, d = Math.ceil(m.actualBoundingBoxDescent / K) + f.sp;
      if (c === ' ') { text.push(`glyph 32 0 0 0 0 0 0 ${(m.width / K / f.em).toFixed(4)}`); continue; }
      const p = put(l + r, a + d, f.sp, q => { q.font = `${f.w} ${f.em * K}px S`; q.fillText(c, l * K, a * K); });
      text.push(`glyph ${c.codePointAt(0)} ${p.join(' ')} ${(-l / f.em).toFixed(4)} ${(a / f.em).toFixed(4)} ${(m.width / K / f.em).toFixed(4)}`);
    }
    if (f.n !== 'digits') { g.font = `${f.w} ${f.em * K}px S`; const s = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.,-'; for (const a of s) for (const b of s) { const k = (g.measureText(a + b).width - adv[a] - adv[b]) / K / f.em; if (Math.abs(k) > 0.006) text.push(`kern ${a.charCodeAt(0)} ${b.charCodeAt(0)} ${k.toFixed(4)}`); } }
  }
  const IE = 64, IS = 7; text.push(`face icon ${IE} ${IS} 1`); let id = 0;
  for (const [n, v] of Object.entries(icons)) {
    const p = put(IE + IS * 2, IE + IS * 2, IS, q => { q.setTransform(IE * K / 24, 0, 0, IE * K / 24, IS * K, IS * K); q.lineJoin = 'miter'; q.lineCap = 'butt'; const [d, s, fill, d2, s2] = v; if (s) { q.lineWidth = s; q.stroke(new Path2D(d)); } else q.fill(new Path2D(d), 'evenodd'); if (fill) q.fill(new Path2D(fill), 'evenodd'); if (d2) { q.lineWidth = s2; q.stroke(new Path2D(d2)); } });
    text.push(`icon ${n} ${p.join(' ')}`); id++;
  }
  const o = document.createElement('canvas'); o.width = W; o.height = H; const og = o.getContext('2d'), im = og.createImageData(W, H); for (let i = 0; i < W * H; i++) { im.data[i * 4] = im.data[i * 4 + 1] = im.data[i * 4 + 2] = atlas[i]; im.data[i * 4 + 3] = 255; } og.putImageData(im, 0, 0);
  return { png: o.toDataURL('image/png').split(',')[1], text: text.join('\n') + '\n', used: y + row };
};
(async () => {
  const b = await chromium.launch(); const p = await b.newPage(); await p.setContent(`<style>@font-face{font-family:S;font-weight:600;src:url(data:font/woff2;base64,${b64(f6)})}@font-face{font-family:S;font-weight:800;src:url(data:font/woff2;base64,${b64(f8)})}</style><b style="font:600 20px S">a</b><b style="font:800 20px S">b</b>`); await p.evaluate(() => document.fonts.ready);
  const r = await p.evaluate(page, { chars, icons }); fs.writeFileSync(path.join(out, 'Font.png'), Buffer.from(r.png, 'base64')); fs.writeFileSync(path.join(out, 'Font.txt'), r.text); console.log('used rows', r.used, 'lines', r.text.split('\n').length); await b.close();
})();
