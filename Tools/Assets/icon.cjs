// Draws the app icon: the mark above a winding road at first light.
// Usage: node icon.cjs <output folder>   writes icon.png (1024, opaque), icon_front.png, icon_back.png (adaptive, 864) and icon_round.png
const { chromium } = require('playwright'); const path = require('path'), fs = require('fs');
const out = process.argv[2]; fs.mkdirSync(out, { recursive: true });

const defs = `<defs>
 <linearGradient id="sky" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#0b2140"/><stop offset=".42" stop-color="#0f7fa3"/><stop offset=".66" stop-color="#25c3cf"/><stop offset=".76" stop-color="#ffc98a"/><stop offset="1" stop-color="#ff7a45"/></linearGradient>
 <radialGradient id="sun" cx=".5" cy=".5" r=".5"><stop offset="0" stop-color="#fff4dc"/><stop offset=".22" stop-color="#ffd9a0" stop-opacity=".95"/><stop offset="1" stop-color="#ff9a55" stop-opacity="0"/></radialGradient>
 <linearGradient id="near" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#0c2b45"/><stop offset="1" stop-color="#061422"/></linearGradient>
 <linearGradient id="far" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#16607d"/><stop offset="1" stop-color="#0f3f5c"/></linearGradient>
 <linearGradient id="road" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#5d7488"/><stop offset="1" stop-color="#20303f"/></linearGradient>
 <linearGradient id="white" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ffffff"/><stop offset="1" stop-color="#dff3f7"/></linearGradient>
 <filter id="soft" x="-30%" y="-30%" width="160%" height="160%"><feGaussianBlur stdDeviation="16"/></filter></defs>`;

// a 1080 square; launchers show the middle 720 and may cut it to a circle
const back = `<rect width="1080" height="1080" fill="url(#sky)"/><circle cx="640" cy="742" r="330" fill="url(#sun)"/>
 <path d="M0 800 L150 690 L300 770 L430 668 L610 790 L760 700 L900 770 L1080 660 V1080 H0Z" fill="url(#far)"/>
 <path d="M0 900 C180 800 330 812 520 850 C740 892 900 846 1080 780 V1080 H0Z" fill="url(#near)"/>
 <path d="M250 1080 C330 1000 700 985 690 925 C684 890 560 885 566 858 C570 842 620 838 640 836 L655 839 C634 846 612 851 612 864 C612 888 800 890 812 942 C824 1000 640 1030 640 1080Z" fill="url(#road)"/>
 <path d="M446 1080 C500 1022 760 1000 752 934 C746 894 590 886 590 861" fill="none" stroke="#ffd9a0" stroke-opacity=".75" stroke-width="7" stroke-dasharray="34 26"/>`;
const mark = (x, y, k, extra = '') => `<g transform="translate(${x} ${y}) scale(${k})" ${extra}><path d="M0 100 L46 8 L70 8 L24 100Z"/><path d="M62 100 L86 52 L110 100Z" fill-opacity=".78"/><path d="M60 28 L76 28 L125 100 L101 100Z"/></g>`;
const front = `${mark(303, 262, 3.8, 'fill="#03131f" fill-opacity=".55" filter="url(#soft)"')}${mark(303, 250, 3.8, 'fill="url(#white)"')}`;

const svg = (body, box, size, clip = '') => `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="${box}">${defs}${clip}${body}</svg>`;
const files = {
  'icon_back.png': [svg(back, '0 0 1080 1080', 864), 864], 'icon_front.png': [svg(front, '0 0 1080 1080', 864), 864], 'icon.png': [svg(back + front, '130 130 820 820', 1024), 1024],
  'icon_round.png': [svg(`<g clip-path="url(#r)">${back}${front}</g>`, '130 130 820 820', 1024, '<clipPath id="r"><circle cx="540" cy="540" r="405"/></clipPath>'), 1024]
};
(async () => {
  const b = await chromium.launch();
  for (const [name, [s, size]] of Object.entries(files)) { const p = await b.newPage({ viewport: { width: size, height: size } }); await p.setContent('<style>html,body{margin:0;background:transparent}svg{display:block}</style>' + s); await p.screenshot({ path: path.join(out, name), omitBackground: true }); await p.close(); }
  await b.close();
})();
