# sparkle.py picture... : counts isolated bright pixels (dots that will flicker in motion) and says where they gather
import sys, numpy as np
from PIL import Image
for f in sys.argv[1:]:
    a = np.asarray(Image.open(f).convert('RGB')).astype(np.float32) / 255
    y = a @ np.array([0.3, 0.59, 0.11], np.float32)
    c = y[1:-1, 1:-1]
    n = np.stack([y[1+i:y.shape[0]-1+i, 1+j:y.shape[1]-1+j] for i in (-1,0,1) for j in (-1,0,1) if i or j])
    # brighter than at least six of eight neighbours by a clear step
    k = ((c[None] - n) > 0.22).sum(0) >= 6
    ys, xs = np.nonzero(k)
    cells = {}
    for yy, xx in zip(ys, xs): cells[(yy // 54, xx // 100)] = cells.get((yy // 54, xx // 100), 0) + 1
    top = sorted(cells.items(), key=lambda e: -e[1])[:6]
    print(f.split('/')[-1], len(xs), ' '.join('x%d-%d,y%d-%d:%d' % (b*100, b*100+99, r*54, r*54+53, v) for (r, b), v in top))
