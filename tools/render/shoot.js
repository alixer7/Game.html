// Screenshots every exported frame with the three.js viewer in headless Chromium.
// usage: node shoot.js <viewer dir> <build dir (tex/, frames/)> <frames dir> <out dir>
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const [viewerDir, buildDir, framesDir, outDir] = process.argv.slice(2);
const mobile = process.argv.includes('--mobile'); // phone preview: 1560 x 720 CSS px at 2x = 3120 x 1440
const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.png': 'image/png', '.bin': 'application/octet-stream' };

const server = http.createServer((req, res) => {
  const url = decodeURIComponent(req.url.split('?')[0]);
  let file = null;
  if (url.startsWith('/viewer/')) file = path.join(viewerDir, url.slice(8));
  else if (url.startsWith('/tex/')) file = path.join(buildDir, 'tex', url.slice(5));
  else if (url.startsWith('/frames/')) file = path.join(framesDir, url.slice(8));
  if (!file || !fs.existsSync(file)) { res.writeHead(404); res.end(); return; }
  res.writeHead(200, { 'Content-Type': types[path.extname(file)] || 'application/octet-stream' });
  fs.createReadStream(file).pipe(res);
});

(async () => {
  await new Promise(r => server.listen(0, '127.0.0.1', r));
  const port = server.address().port;
  const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
  const page = await browser.newPage({ viewport: mobile ? { width: 1560, height: 720 } : { width: 1280, height: 720 }, deviceScaleFactor: 2 });
  page.on('console', m => { if (m.type() === 'error') console.error('page:', m.text()); });
  page.on('pageerror', e => console.error('page error:', e.message));
  const frames = fs.readdirSync(framesDir).filter(f => /^frame_\d+\.json$/.test(f)).sort((a, b) => parseInt(a.slice(6)) - parseInt(b.slice(6)));
  for (const f of frames) {
    const name = f.replace('.json', '');
    await page.goto(`http://127.0.0.1:${port}/viewer/index.html?frame=${name}${mobile ? '&mobile=1' : ''}`);
    await page.waitForFunction(() => window.__ready === true, null, { timeout: 600000 });
    const out = path.join(outDir, name + '.png');
    await page.screenshot({ path: out });
    console.log('wrote', out);
  }
  await browser.close();
  server.close();
})().catch(e => { console.error(e); process.exit(1); });
