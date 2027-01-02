// Headless smoke test of the browser app (src/Mite.Web). Regression checks:
//
//  1. Boot race — change the shape while the first shape is still loading.
//     Before 1.2.6 the default net was traced with the placeholder size, so
//     the spacing was 4 % of 1 instead of 4 % of the mesh and the app sat
//     on "tracing…" for minutes. The trace must now finish and its spacing
//     must scale with the mesh (~0.226 on the default catenoid).
//  2. Mid-trace shape switches still resolve.
//  3. Component strips name the plugin component of the active mode / net
//     and no icon fails to load.
//  4. The section choice reaches the kernel (1.2.5's binding dropped it):
//     a round bar sweeps as a tube and gets its own utilization.
//  4c. The theme toggle recolours the 3D viewer through Mite.Core's palette:
//     dark-theme family colours on the black page, marks and seed per theme.
//  5. Layouts: the border web ends every curve on the border (no T-junctions),
//     the guide web crosses at every node of the section through the seed,
//     the fill still traces, the legend explains the viewport markers.
//  6.–8. Lath sections, structure, kinetics.
//  9. Kinetic strain per state: one utilization per lath and state, the
//     envelope over the motion, and lath colours that follow the fold slider.
//  10.–13. The design in the address (round trip, hostile values, own mesh), the examples, no leaked geometry, the
//     section bar, and the phone layout with press-and-hold for the seed.
//  14. Undo and redo (buttons, keys, slider runs, picked supports, own mesh), and the view kept while a surface changes.
//  15. One result at a time on the model (pieces, structure, motion), the legend matching the colours, and the switch between them.
//  16. Results follow the section, span and loads: solved again at once when quick, else marked out of date and no kit to download.
//  17. Exports: DXF, OBJ and patterns at true size, what the model shows, the picture with its colour bar.
//  18. Without a mouse: names, chip groups and shape list by key, the model turned and its laths picked by key, text contrast.
//  19. Drawing only when the picture changes, laths that ride along with a dragged shape, one trace on release, a web without diagonals.
//  20. The motion played between its solved states, its player on the model, the view that takes it in, and rest on solved states.
//  21. The key on the model (colours, counts, plain words, families switched there) and the help for this net; both fit on a phone.
//  22. The result on the model solved again for a new net or size, the others waiting on their switch, slow ones only when asked.
//  23. Joints on the cutting patterns: on both laths, where the other one passes in 3D, at its angle on flat laths.
//  5b. Chebyshev angle map (node angles, cell integrals, coloured cells, lock
//     angle recolours in place) and isocurve labels (one per curve, its level).
//
// Usage (needs a published site and a static server):
//   dotnet publish src/Mite.Web -c Release -o /tmp/miteweb -p:RunAOTCompilation=false
//   (cd /tmp/miteweb/wwwroot && python3 -m http.server 8765 &)
//   npm i playwright        # once; the browser comes from PLAYWRIGHT_BROWSERS_PATH
//   node tools/web-smoke.js [http://localhost:8765]
//
// Exits 1 on the first failed check.

const { chromium } = require('playwright');

const base = process.argv[2] || 'http://localhost:8765';
const fails = [];
const check = (ok, what) => { console.log((ok ? 'PASS ' : 'FAIL ') + what); if (!ok) fails.push(what); };

(async () => {
  const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM || undefined,
    // software WebGL: newer Chrome needs the explicit opt-in on a machine without a GPU (a CI runner)
    args: ['--use-gl=swiftshader', '--enable-unsafe-swiftshader', '--enable-webgl', '--ignore-gpu-blocklist'],
  });
  console.log(`browser: ${process.env.CHROMIUM || 'Playwright Chromium'} ${browser.version()}`);
  // reduced motion: a motion that was run is shown at its end at once; section 20 watches it play
  const page = await browser.newPage({ viewport: { width: 1600, height: 1000 }, reducedMotion: 'reduce' });
  const errors = [];
  const consoleErrors = [];
  const pickShape = async (k) => { await page.click('#shape-current'); await page.click(`#shape-list [data-shape=${k}]`); };
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => { if (m.type() === 'error' && !/status of 404/.test(m.text())) consoleErrors.push(m.text()); });
  page.on('crash', () => consoleErrors.push('the page crashed'));
  await page.goto(`${base}/index.html?v=${Date.now()}`);
  const booted = await page.waitForFunction(() => document.getElementById('boot').classList.contains('hidden'), null, { timeout: 180000 }).then(() => true, () => false);
  if (!booted) {
    // say why, instead of a bare timeout: the boot line, WebGL, and every error the page or its worker logged
    const why = await page.evaluate(() => ({
      text: document.getElementById('boot-text')?.textContent,
      webgl: !!document.createElement('canvas').getContext('webgl2'),
    })).catch((e) => ({ text: 'page not readable: ' + e.message }));
    check(false, `the app boots within 3 min (stuck at "${why.text}", WebGL2 ${why.webgl ? 'available' : 'NOT available'})`);
    for (const e of [...new Set([...errors, ...consoleErrors])].slice(0, 12)) console.log('  error: ' + e.slice(0, 400));
    await browser.close();
    process.exit(1);
  }

  // 1. shape change during the first load
  await pickShape('catenoid');
  const idle = async (ms) => page.waitForFunction(() => document.getElementById('busy').classList.contains('hidden'), null, { timeout: ms }).then(() => true, () => false);
  check(await idle(120000), 'shape change during the first load finishes (no boot race)');
  const st = await page.evaluate(() => ({ spacing: window.__mite.netData?.resolvedSpacing, size: window.__mite.size, net: window.__mite.net, curves: (window.__mite.netData?.countA || 0) + (window.__mite.netData?.countB || 0) }));
  check(st.net === 'asymptotic' && st.curves > 0, `default asymptotic net traced (${st.curves} curves)`);
  check(st.spacing > 0.03 * st.size && st.spacing < 0.05 * st.size, `spacing scales with the loaded mesh (${st.spacing?.toFixed(3)} of size ${st.size?.toFixed(2)})`);

  // 2. switch mid-trace
  await pickShape('hyperboloid');
  await page.waitForTimeout(1200);
  await pickShape('torus');
  check(await idle(180000), 'switching the shape mid-trace resolves');
  check((await page.evaluate(() => window.__mite.shape)) === 'torus', 'last shape wins');

  // 3. component strips and icons
  await page.click('#nets [data-net=geodesicBoth]');
  check(await idle(180000), 'geodesic net traces');
  const strip = await page.$eval('#gh-net', (e) => ({ hidden: e.classList.contains('hidden'), text: e.textContent, src: e.querySelector('img').getAttribute('src') }));
  check(!strip.hidden && /Geodesic Net/.test(strip.text) && /GeodesicNet\.png$/.test(strip.src), `net strip names the component (${strip.text.trim()})`);
  await page.click('#modes [data-mode=K]');
  await page.waitForTimeout(500);
  const ms = await page.$eval('#gh-mode', (e) => ({ hidden: e.classList.contains('hidden'), text: e.textContent }));
  check(!ms.hidden && /Gaussian Curvature/.test(ms.text), `mode strip names the component (${ms.text.trim()})`);
  await page.click('#modes [data-mode=shaded]');
  await page.waitForTimeout(300);
  check(await page.$eval('#gh-mode', (e) => e.classList.contains('hidden')), 'mode strip hides for plain shading');
  // 4b. isolated umbilics: the triaxial ellipsoid 1.5 × 1 × 0.7 has exactly four,
  //     all lemons (index +½) at (±1.264, 0, ±0.377); the torus has none
  await pickShape('ellipsoid'); await idle(180000);
  await page.check('#umb'); await idle(180000);
  const umb = await page.evaluate(() => { const c = window.__mite.curv; return c && { n: c.umbilicIndex.length, sum: c.umbilicIndex.reduce((a, b) => a + b, 0), pts: c.umbilicPoints }; });
  const x0 = 1.5 * Math.sqrt((2.25 - 1) / (2.25 - 0.49)), z0 = 0.7 * Math.sqrt((1 - 0.49) / (2.25 - 0.49));
  const worst = umb && umb.n ? Math.max(...[...Array(umb.n).keys()].map((i) => Math.abs(Math.abs(umb.pts[3 * i]) - x0) + Math.abs(umb.pts[3 * i + 1]) + Math.abs(Math.abs(umb.pts[3 * i + 2]) - z0))) : 99;
  check(umb && umb.n === 4 && Math.abs(umb.sum - 2) < 1e-9 && worst < 0.15, `ellipsoid: four isolated umbilics, index sum 2, at (±${x0.toFixed(3)}, 0, ±${z0.toFixed(3)}) (${umb?.n} found, sum ${umb?.sum}, worst offset ${worst.toFixed(3)})`);
  // 4c. the theme toggle recolours the viewer through Mite.Core's palette (palette.js): the dark page gets the dark
  //     theme's family colours (famA #5b6bff, not the light theme's #2a3cff as before 2026-11-07), the umbilic marks
  //     turn neon yellow (ink on white), and the seed the brand neon; toggling back restores the light colours
  const themeColours = () => page.evaluate(() => {
    const v = window.__mite.viewer, hex = (c) => '#' + c.getHex().toString(16).padStart(6, '0');
    const line = (fam) => { const o = v.curveObjects.find((c) => c.family === fam); return o && hex(o.line.material.color); };
    const overlay = (tag) => { const o = v.overlayGroup.children.find((c) => c.userData.tag === tag); return o && hex(o.material.color); };
    return { theme: document.documentElement.dataset.theme || 'light', dark: v.dark, A: line('A'), B: line('B'), umb: overlay('umb'), lemon: overlay('umbLemon'), seed: v.dirHandle ? hex(v.dirHandle.material.color) : overlay('seed'), wire: v.wire && hex(v.wire.material.color), css: getComputedStyle(document.documentElement).getPropertyValue('--famA').trim() };
  });
  const themeLight = await themeColours();
  await page.click('#theme'); await page.waitForTimeout(300);
  const themeDark = await themeColours();
  await page.click('#theme'); await page.waitForTimeout(300);
  const themeBack = await themeColours();
  const light = { A: '#2a3cff', B: '#ff1f4f', umb: '#0a0a0a', lemon: '#ff1f4f', seed: '#00a653' }, darkExp = { A: '#5b6bff', B: '#ff3d6a', umb: '#d9ff00', lemon: '#ff3d6a', seed: '#00ff85' };
  const same = (a, e) => Object.keys(e).every((k) => a[k] === e[k]);
  check(themeLight.theme === 'light' && same(themeLight, light) && themeDark.theme === 'dark' && themeDark.dark && same(themeDark, darkExp) && themeDark.css === darkExp.A,
    `theme toggle recolours the families, marks and seed per theme (light A ${themeLight.A} B ${themeLight.B} marks ${themeLight.umb} seed ${themeLight.seed} → dark A ${themeDark.A} B ${themeDark.B} marks ${themeDark.umb} seed ${themeDark.seed})`);
  check(themeBack.theme === 'light' && same(themeBack, light) && themeBack.wire === (themeLight.wire || themeBack.wire), 'toggling back restores the light theme colours');
  await pickShape('torus'); await idle(180000);
  const umbT = await page.evaluate(() => window.__mite.curv && window.__mite.curv.umbilicIndex.length);
  check(umbT === 0, `torus: no isolated umbilic (${umbT})`);
  await page.uncheck('#umb');

  // 5. layouts: the default symmetric web has every end on the border or at a
  //    node and no T-junction; the border web and the evenly spaced fill still trace
  await pickShape('catenoid'); await idle(180000);
  await page.click('#nets [data-net=asymptotic]'); await idle(180000);
  const sym = await page.evaluate(() => ({ layout: window.__mite.layout, web: window.__mite.netData?.web, ends: window.__mite.netData?.endClasses || [], t: window.__mite.netData?.crossings?.tJunctions }));
  check(sym.layout === 3 && sym.web && sym.web.rotational && sym.web.quads > 50, `symmetric web on the catenoid is rotational (${sym.web?.quads} quads)`);
  check(sym.ends.every((c) => c === 0) && sym.t === 0, 'symmetric web: no T-junctions, no stray ends');
  check(sym.web.diagonalError[0] < 1e-3, `rotational web: meridian diagonals are geodesic (${sym.web.diagonalError[0].toExponential(1)})`);
  await page.click("#layouts [data-layout='1']"); await idle(180000);
  const web = await page.evaluate(() => ({ layout: window.__mite.layout, ends: window.__mite.netData?.endClasses || [], n: (window.__mite.netData?.countA || 0) + (window.__mite.netData?.countB || 0) }));
  check(web.layout === 1 && web.n > 20 && web.ends.every((c) => c === 0), `border web: ${web.n} curves, every end on the border (${web.ends.filter((c) => c !== 0).length} not)`);
  // the guide web: nodes every Spacing along the horizontal section through the
  // seed, both families through every node, every curve rim to rim
  await page.click("#layouts [data-layout='4']"); await idle(180000);
  const gd = await page.evaluate(() => {
    const d = window.__mite.netData; const nodes = []; for (let i = 0; i + 2 < (d?.guideNodes || []).length; i += 3) nodes.push([d.guideNodes[i], d.guideNodes[i + 1], d.guideNodes[i + 2]]);
    const dist = (p, c) => { let b = 1e9; for (let i = 0; i + 1 < c.length; i++) { const a = c[i], q = c[i + 1]; const ab = [q[0] - a[0], q[1] - a[1], q[2] - a[2]]; const l2 = ab[0] ** 2 + ab[1] ** 2 + ab[2] ** 2; const t = l2 < 1e-30 ? 0 : Math.max(0, Math.min(1, ((p[0] - a[0]) * ab[0] + (p[1] - a[1]) * ab[1] + (p[2] - a[2]) * ab[2]) / l2)); b = Math.min(b, Math.hypot(a[0] + t * ab[0] - p[0], a[1] + t * ab[1] - p[1], a[2] + t * ab[2] - p[2])); } return b; };
    const through = Math.max(...nodes.map((p) => Math.max(Math.min(...d.a.map((c) => dist(p, c))), Math.min(...d.b.map((c) => dist(p, c))))));
    return { layout: window.__mite.layout, nodes: nodes.length, a: d?.countA || 0, b: d?.countB || 0, ends: d?.endClasses || [], through, spacing: d?.resolvedSpacing, guide: d?.guide?.length || 0 };
  });
  check(gd.layout === 4 && gd.guide > 10 && gd.nodes >= 10 && gd.a === gd.nodes && gd.b === gd.nodes, `guide web on the catenoid: ${gd.nodes} nodes along the section through the seed, ${gd.a} + ${gd.b} curves`);
  check(gd.through < 1e-3 * gd.spacing && gd.ends.every((c) => c === 0), `guide web: both families through every node (within ${gd.through?.toExponential(1)}), every end on the rim (${gd.ends.filter((c) => c !== 0).length} not)`);
  await page.click("#layouts [data-layout='0']"); await idle(180000);
  const fill = await page.evaluate(() => ({ layout: window.__mite.layout, n: (window.__mite.netData?.countA || 0) + (window.__mite.netData?.countB || 0), legend: document.getElementById('end-legend').textContent }));
  check(fill.layout === 0 && fill.n > 20, `evenly spaced fill traces (${fill.n} curves)`);
  check(/seed/.test(fill.legend), 'marker legend names the seed');
  await page.click("#layouts [data-layout='3']"); await idle(180000);

  // 5b. panels: the curvature-line net of the catenoid (meridians and parallels — a conjugate net on a
  //     surface of revolution) gives planar panels; the asymptotic web the skewest ones (Liu et al. 2006);
  //     planarizing the asymptotic panels makes them flat only by leaving the surface
  await page.click('#nets [data-net=conjugate]'); await idle(180000);
  await page.check('#panels'); await idle(180000);
  const pc = await page.evaluate(() => window.__mite.panels);
  check(pc && !pc.error && pc.quads > 50 && pc.meanPlanarity < 0.004 && pc.planarShare > 0.9, `curvature-line panels are planar (${pc?.error || `${pc?.quads} quads, mean planarity ${pc?.meanPlanarity?.toExponential(1)}, ${Math.round(100 * (pc?.planarShare || 0))} % ≤ 0.01`})`);
  const panelMesh = await page.evaluate(() => window.__mite.viewer.overlayGroup.children.find((c) => c.userData.tag === 'panels')?.geometry.index.count || 0);
  check(panelMesh >= 3 * (pc?.quads || 0), `panels drawn in the viewport (${panelMesh} indices)`);
  await page.click('#planarize'); await idle(180000);
  const pq = await page.evaluate(() => window.__mite.panels);
  const size = await page.evaluate(() => window.__mite.size);
  check(pq && pq.planarized && pq.planarizedMaxDeviation < 0.2 * pq.maxDeviation && pq.maxMove < 0.01 * size, `curvature-line panels planarize almost in place (deviation ${pq?.maxDeviation?.toExponential(1)} → ${pq?.planarizedMaxDeviation?.toExponential(1)}, nodes moved up to ${pq?.maxMove?.toExponential(1)}, ${pq?.planarizeIterations} iterations)`);
  await page.click('#nets [data-net=asymptotic]'); await idle(180000);
  const pa = await page.evaluate(() => window.__mite.panels);
  check(pa && !pa.error && pa.quads > 50 && pa.meanPlanarity > 4 * (pc?.meanPlanarity || 0) && pa.meanPlanarity > 0.004, `asymptotic panels are skew (mean planarity ${pa?.meanPlanarity?.toExponential(1)} vs ${pc?.meanPlanarity?.toExponential(1)} for curvature lines)`);
  await page.click('#planarize'); await idle(180000);
  const pp = await page.evaluate(() => window.__mite.panels);
  check(pp && pp.planarized && pp.maxMove > 20 * (pq?.maxMove || 0) && pp.maxOffSurface > 10 * (pq?.maxOffSurface || 0), `asymptotic panels flatten only by leaving the surface (nodes moved up to ${pp?.maxMove?.toExponential(1)} vs ${pq?.maxMove?.toExponential(1)}; deviation ${pp?.maxDeviation?.toExponential(1)} → ${pp?.planarizedMaxDeviation?.toExponential(1)} after ${pp?.planarizeIterations} iterations)`);
  const recipe = await page.$eval('#recipe', (e) => e.textContent);
  check(/Net Topology .*Planarize Mesh/.test(recipe), 'recipe names Net Topology → Planarize Mesh');
  await page.uncheck('#panels'); await idle(60000);
  check(await page.evaluate(() => !window.__mite.panels && !window.__mite.viewer.overlayGroup.children.some((c) => c.userData.tag === 'panels')), 'panels clear when switched off');
  // 5b. the Chebyshev angle map: every node carries its shear angle, every
  //     cell its Hazzidakis integral; the cells are drawn coloured, the lock
  //     angle recolours without a new trace; isocurves carry their level and
  //     one label each
  await page.click('#nets [data-net=chebyshev]'); await idle(180000);
  const cheb = await page.evaluate(() => {
    const c = window.__mite.netData?.chebyshev, cells = window.__mite.viewer.overlayGroup.children.find((o) => o.userData.tag === 'cells');
    return c && { nodes: c.nodeCount, cells: c.cellCount, angles: c.angles.length, finite: c.angles.filter((w) => w > 0 && w < 180).length, min: c.minAngle, max: c.maxAngle, total: c.totalCurvature,
      k: c.cellCurvature.length, drawn: cells ? cells.geometry.index.count : 0, legend: document.getElementById('clegend').classList.contains('hidden') ? '' : document.getElementById('clegend').textContent, stats: document.getElementById('net-stats').textContent };
  });
  check(cheb && cheb.nodes > 20 && cheb.cells > 10 && cheb.angles === cheb.nodes && cheb.k === cheb.cells, `Chebyshev net carries ${cheb?.nodes} node angles and ${cheb?.cells} cell integrals`);
  // the default net on the catenoid (8 nodes per side) runs into the catenoid's curvature and locks at its far corners:
  // the angles must stay strictly inside (0°, 180°) and the locked count must be exactly the nodes outside the lock band
  check(cheb && cheb.finite >= cheb.nodes - 4 && cheb.min > 0 && cheb.max < 180 && cheb.min < 90 && cheb.max > 90, `shear angles ${cheb?.min.toFixed(1)}° … ${cheb?.max.toFixed(1)}° around the 90° seed`);
  const lockCount = await page.evaluate(() => { const c = window.__mite.netData.chebyshev; return { outside: c.angles.filter((w) => w >= 0 && (w < 45 || w > 135)).length, stated: +(document.getElementById('net-stats').textContent.match(/(\d+) locked/) || [0, -1])[1] }; });
  check(lockCount.outside === lockCount.stated, `locked count is the nodes outside 45° … 135° (${lockCount.stated})`);
  check(cheb && cheb.total < 0 && Math.abs(cheb.total) < 4 * Math.PI * Math.tanh(1.2), `the catenoid's cells read negative curvature, less than the whole band's Gauss image 4π tanh 1.2 (∬K dA = ${cheb?.total.toFixed(3)})`);
  check(cheb && cheb.drawn === 6 * cheb.cells && /shear angle/.test(cheb.legend) && /Hazzidakis/.test(cheb.stats), `angle map drawn (${cheb?.drawn / 6} cells) with its legend`);
  const before = await page.$eval('#net-stats', (e) => +(e.textContent.match(/(\d+) locked/) || [0, -1])[1]);
  await page.$eval('#lockangle', (e) => { e.value = '80'; e.dispatchEvent(new Event('input', { bubbles: true })); });
  await page.waitForTimeout(200);
  const after = await page.evaluate(() => ({ locked: +(document.getElementById('net-stats').textContent.match(/(\d+) locked/) || [0, -1])[1], legend: document.getElementById('clegend').textContent, busy: !document.getElementById('busy').classList.contains('hidden') }));
  check(after.locked > before && after.locked >= 0 && /80°/.test(after.legend) && !after.busy, `lock angle 45° → 80° recolours in place: ${before} → ${after.locked} nodes locked`);
  await page.$eval('#lockangle', (e) => { e.value = '45'; e.dispatchEvent(new Event('input', { bubbles: true })); });
  await page.uncheck('#anglemap'); await page.waitForTimeout(100);
  check(await page.evaluate(() => !window.__mite.viewer.overlayGroup.children.some((o) => o.userData.tag === 'cells') && document.getElementById('clegend').classList.contains('hidden')), 'angle map off removes the cells and the legend');
  await page.check('#anglemap');
  await page.click('#nets [data-net=isocurves]'); await idle(180000);
  const iso = await page.evaluate(() => {
    const d = window.__mite.netData, labels = [...document.querySelectorAll('.labels .label')];
    return { curves: d.countA, levels: d.curveLevels?.length, values: d.levelValues?.length, labels: labels.length, texts: labels.map((l) => +l.textContent),
      onLevel: labels.every((l) => d.levelValues.some((v) => Math.abs(v - +l.textContent) <= 0.5 * Math.pow(10, -(l.textContent.split('.')[1] || '').length))) };
  });
  check(iso.levels === iso.curves && iso.values === 12 && iso.curves >= 12, `every isocurve carries its level (${iso.curves} curves, ${iso.values} levels)`);
  check(iso.labels === Math.min(400, iso.curves) && iso.onLevel, `one label per isocurve showing its level (${iso.labels})`);
  await page.uncheck('#isolabels'); await page.waitForTimeout(100);
  check((await page.$$eval('.labels .label', (l) => l.length)) === 0, 'labels off removes them');
  await page.check('#isolabels');
  await page.click('#nets [data-net=asymptotic]'); await idle(180000);
  check((await page.$$eval('.labels .label', (l) => l.length)) === 0, 'another net clears the labels');

  // 6. one section for every lath; the section choice reaches the kernel
  await page.check('#solid'); await idle(180000);
  const rect = await page.evaluate(() => ({ faces: window.__mite.viewer.overlayGroup.children.find((c) => c.userData.tag === 'sweepAll')?.geometry.index.count || 0, util: window.__mite.lathUtil?.length }));
  await page.selectOption('#section', '1'); await idle(180000);
  const round = await page.evaluate(() => window.__mite.viewer.overlayGroup.children.find((c) => c.userData.tag === 'sweepAll')?.geometry.index.count || 0);
  check(rect.faces > 0 && rect.util > 20, `every lath swept and checked (${rect.util} laths)`);
  check(round > 3 * rect.faces, `round bars sweep as tubes (${round} vs ${rect.faces} indices)`);
  await page.uncheck('#solid'); await page.selectOption('#section', '0'); await idle(180000);

  // 7. structure: equilibrium and the joint model
  await page.click('#frame'); await idle(180000);
  const fr = await page.evaluate(() => window.__mite.frame);
  check(!fr.error && fr.equilibriumError < 1e-8 && Math.abs(fr.reactionSum - fr.totalLoad) < 1e-6 * fr.totalLoad, `frame in equilibrium (${fr.error || fr.equilibriumError?.toExponential(1)})`);
  check(fr.joints > 50, `every crossing is a frame node (${fr.joints} joints)`);

  // 7b. pieces: the catenoid web cut into 6 m stock with a 300 mm splice, a 150 mm joint margin, a 3 mm kerf
  await page.click('#piecesrun'); await idle(180000);
  const pcs = await page.evaluate(() => {
    const r = window.__mite.pieces, o = { stock: +document.getElementById('pstock').value, splice: +document.getElementById('psplice').value, margin: +document.getElementById('pmargin').value, kerf: +document.getElementById('pkerf').value };
    const toM = (() => { const s = window.__mite.stats; const dx = s.max[0] - s.min[0], dy = s.max[1] - s.min[1]; return (+document.getElementById('span').value) / Math.max(dx, dy); })();
    const len = (pts) => { let L = 0; for (let i = 1; i < pts.length; i++) L += Math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1], pts[i][2] - pts[i - 1][2]); return L; };
    const laths = [...window.__mite.netData.a, ...window.__mite.netData.b];
    const lathLen = laths.reduce((a, l) => a + len(l), 0);
    const boardLoads = r.boardPieces.map((b) => b.reduce((a, i) => a + r.pieceLengths[i], 0) + (b.length - 1) * (o.kerf / 1000 / toM));
    const overlays = window.__mite.viewer.overlayGroup.children.filter((c) => /^piece/.test(c.userData.tag)).length;
    const cuts = window.__mite.viewer.overlayGroup.children.find((c) => c.userData.tag === 'cuts')?.geometry.attributes.position.count || 0;
    return { r, o, toM, lathLen, longestM: r.longestPiece * toM, shortestM: r.shortestPiece * toM, minClearMm: r.minClearance * toM * 1000, spliceM: o.splice / 1000,
      maxLoad: Math.max(...boardLoads) * toM, pieceSum: r.pieceLengths.reduce((a, b) => a + b, 0), overlays, cuts,
      stats: document.getElementById('pieces-stats').textContent, nLaths: laths.length };
  });
  check(pcs.r && !pcs.r.error && pcs.r.laths === pcs.nLaths && pcs.r.pieces > pcs.r.laths, `laths cut into pieces (${pcs.r?.error || `${pcs.r.laths} laths → ${pcs.r.pieces} pieces, ${pcs.r.splices} splices`})`);
  check(pcs.longestM <= pcs.o.stock + 1e-6, `every piece fits the stock (longest ${pcs.longestM.toFixed(2)} of ${pcs.o.stock} m)`);
  check(pcs.r.joints > 50 && pcs.minClearMm >= pcs.o.margin - 1e-6, `every cut clears the joints by the margin (nearest ${pcs.minClearMm.toFixed(0)} ≥ ${pcs.o.margin} mm, ${pcs.r.joints} joints)`);
  // the pieces carry the laths plus half a splice at each side of every cut
  check(Math.abs(pcs.pieceSum - (pcs.lathLen + pcs.r.splices * pcs.spliceM / pcs.toM)) < 1e-6 * pcs.lathLen, `pieces add up to the laths plus the splices (${(pcs.pieceSum * pcs.toM).toFixed(2)} = ${(pcs.lathLen * pcs.toM).toFixed(2)} + ${pcs.r.splices} × ${pcs.spliceM} m)`);
  check(pcs.r.boards >= pcs.r.lowerBound && pcs.r.boards <= Math.ceil(11 / 9 * pcs.r.lowerBound + 6 / 9) && pcs.maxLoad <= pcs.o.stock + 1e-6, `boards packed within the FFD guarantee (${pcs.r.boards} boards, lower bound ${pcs.r.lowerBound}, fullest ${pcs.maxLoad.toFixed(2)} m)`);
  check(Math.abs(pcs.r.material - pcs.pieceSum / (pcs.r.boards * pcs.o.stock / pcs.toM)) < 1e-9 && pcs.r.material > 0.5 && pcs.r.material <= 1, `material figure is Σ pieces / (boards × stock) = ${(100 * pcs.r.material).toFixed(1)} %`);
  check(pcs.overlays >= 4 && pcs.cuts === pcs.r.splices && /boards/.test(pcs.stats), `pieces drawn alternately with the cuts marked (${pcs.overlays} overlays, ${pcs.cuts} cut marks)`);
  // a slow machine marks pieces that took over liveMs as out of date instead of cutting them again: not what is checked here
  const liveMs = await page.evaluate(() => { const ms = window.__mite.liveMs; window.__mite.liveMs = 1e9; return ms; });
  await page.check('#pnotches'); await idle(180000);
  const pn = await page.evaluate(() => ({ r: window.__mite.pieces, solid: window.__mite.viewer.overlayGroup.children.find((c) => c.userData.tag === 'notches')?.geometry.index.count || 0 }));
  check(pn.r.lapNotches === 2 * (pn.r.joints - pn.r.mixedCrossings) && pn.r.spliceNotches === 2 * pn.r.splices && pn.solid === 36 * (pn.r.lapNotches + pn.r.spliceNotches), `notch solids: two per crossing and two per cut (${pn.r.lapNotches} + ${pn.r.spliceNotches}, ${pn.solid / 36} boxes)`);
  await page.uncheck('#pnotches'); await idle(180000);
  // balanced pieces: never more pieces, and every piece well above the remainder the greedy cut leaves
  await page.check('#pbalance'); await idle(180000);
  const pb = await page.evaluate(() => { const r = window.__mite.pieces; return { pieces: r.pieces, shortest: r.shortestPiece, boards: r.boards, lb: r.lowerBound }; });
  check(pb.pieces === pcs.r.pieces && pb.shortest > pcs.r.shortestPiece && pb.boards >= pb.lb, `balanced cut: same ${pb.pieces} pieces, shortest ${(pb.shortest * pcs.toM).toFixed(2)} m instead of ${pcs.shortestM.toFixed(2)} m, ${pb.boards} boards (was ${pcs.r.boards})`);
  await page.uncheck('#pbalance'); await idle(180000);
  await page.evaluate((ms) => { window.__mite.liveMs = ms; }, liveMs);
  await page.click('#dl-recipe');
  check(/Lath Segment: .*StockLength/.test(await page.$eval('#recipe', (e) => e.textContent)), 'recipe names Lath Segment with the stock length');

  // 8. kinetics on the 3-fold Enneper: a coarse symmetric web moves
  await pickShape('enneper3'); await idle(180000);
  await page.click('.presets [data-sp="8"]'); await idle(180000);
  await page.click('#kinrun'); await idle(300000);
  const kin = await page.evaluate(() => window.__mite.kin);
  check(kin && !kin.error && kin.states.length >= 5, `kinetics ran (${kin?.error || kin?.states.length + ' states'})`);
  const kl = kin?.states[kin.states.length - 1];
  check(kl && kl.height < 1e-3 * kin.states[0].height && kl.drift < 5e-3 && kl.converged, `the web presses flat (height ${kin?.states[0].height.toFixed(2)} → ${kl?.height.toExponential(1)}, drift ${kl?.drift.toExponential(1)})`);
  // the flat state is a hexagon: the support function of the flat nodes repeats every 60°
  const hex = await page.evaluate(() => {
    const st = window.__mite.kin.states.at(-1), pts = [...st.a, ...st.b].flat();
    const h = (t) => Math.max(...pts.map((q) => q[0] * Math.cos(t) + q[1] * Math.sin(t)));
    let worst = 0;
    for (let d = 0; d < 60; d += 5) { const v = [0, 1, 2, 3, 4, 5].map((k) => h((d + 60 * k) * Math.PI / 180)); worst = Math.max(worst, (Math.max(...v) - Math.min(...v)) / Math.max(...v)); }
    return worst;
  });
  check(hex < 0.04, `the flat web is a hexagon (support function 60°-periodic to ${(hex * 100).toFixed(2)} %)`);
  // 8b. the deployment from the flat kit: pressed flat, kicked out of the flat bifurcation, every scissor opened to its
  //     design angle on a table — the deployed kit within a tenth of the joint spacing of the design (pairwise distances),
  //     the design drawn as a ghost, and the percent done forwarded from the worker to the status line while it runs
  await page.evaluate(() => { const k = window.__mite.kernel, f = k.onWorking; window.__prog = []; k.onWorking = (a, b) => { window.__prog.push([a, b]); f?.(a, b); }; });
  await page.click('#drives [data-drive="deploy"]');
  const t0 = Date.now();
  await page.click('#kinrun'); await idle(600000);
  const dep = await page.evaluate(() => ({ r: window.__mite.kin, prog: window.__prog, ghost: window.__mite.viewer.overlayGroup.children.filter((c) => c.userData.tag === 'design').length, stats: document.getElementById('kin-stats').textContent, targetRow: !document.getElementById('ktarget-row').classList.contains('hidden'), ampRow: document.getElementById('kamp').closest('.row').classList.contains('hidden') }));
  const dr = dep.r, d0 = dr?.states?.[0], dl = dr?.states?.at(-1);
  const depText = dr?.error || `${dr?.states.length} states, ${dr?.scissors} scissors to ${dr?.targetMin.toFixed(0)}° … ${dr?.targetMax.toFixed(0)}°, ${((Date.now() - t0) / 1000).toFixed(1)} s in the browser, kernel ${dr?.ms} ms of which the press ${dr?.pressMs} ms`;
  check(dr && !dr.error && dr.states.length >= 6 && dr.scissors > 50 && dr.designA.length > 0, `deployment ran (${depText})`);
  const d1 = dr?.states?.[1];
  // state 1 is the solve's own first state: the kicked kit settled onto the constraints at fold 0, which takes most of the
  // kick back (the bench's 451-node kit settles to 1e-4 of its rise) and leaves the asymmetry the first step grows from
  check(d0 && d0.height < 1e-6 * dr.designRise && d0.contacts > 10 && dr.pressDrift < 5e-3 && d1 && d1.fold === 0 && d1.height < 0.5 * dr.designRise && dr.states[2].height > 0.2 * dr.designRise, `state 0 is the flat kit on the table (height ${d0?.height.toExponential(1)}, ${d0?.contacts} ends down, press drift ${dr?.pressDrift.toExponential(1)}); state 1 the kick settled (height ${d1?.height.toFixed(3)}), the first step rises to ${dr?.states[2].height.toFixed(3)}`);
  // the coarse web (preset 8) is a rougher mechanism than the bench's 451-node kit (rms 0.047 there): a fifth of the spacing
  check(dl && dl.converged && dl.shapeRms < 0.2 && dl.shapeMax < 1.0 && dl.drift < 5e-3 && dl.asymptotic < 0.5, `deployed kit within a fifth of the spacing of the design (rms ${dl?.shapeRms.toFixed(3)}, largest ${dl?.shapeMax.toFixed(2)}, nodes ${dl?.alignRms.toFixed(3)} after alignment, drift ${dl?.drift.toExponential(1)}, ${dl?.asymptotic.toFixed(2)}° off asymptotic)`);
  check(dl && dl.height > 0.85 * dr.designRise && dl.height < 1.15 * dr.designRise && dl.contacts >= 1 && dl.scissorMiss < 10, `it stands on the table at the design's rise (${dl?.height.toFixed(3)} of ${dr?.designRise.toFixed(3)}, ${dl?.contacts} ends down — the table is one-sided and nothing weighs, scissors within ${dl?.scissorMiss.toFixed(1)}°)`);
  check(dr && Math.abs(dr.kickApplied) === 0.5 && dr.modeStiffness > 0 && dr.modeStiffness < 1e-2 && !dr.mirrored, `kicked along the softest mode into the design's branch (stiffness ${dr?.modeStiffness.toExponential(1)}, kick ${dr?.kickApplied})`);
  check(dep.ghost === dr.designA.length + dr.designB.length && /shape against the design/.test(dep.stats) && dep.targetRow && dep.ampRow, `design ghost drawn (${dep.ghost} laths) and the deployment line in the stats; the target chips replace the amplitude`);
  const stages = [...new Set(dep.prog.map((x) => x[1]))], mono = dep.prog.every((x, i) => i === 0 || x[0] >= dep.prog[i - 1][0] - 1e-9);
  check(dep.prog.length >= 4 && stages.includes('pressing flat') && stages.includes('deploying') && mono && dep.prog.at(-1)[0] <= 1, `percent done forwarded from the worker while it ran (${dep.prog.length} reports, stages ${stages.join(' → ')}, never backwards)`);
  // and the right-angle target on the minimal surface deploys the same shape
  await page.click('#ktarget [data-kt="right"]');
  await page.click('#kinrun'); await idle(600000);
  const dep2 = await page.evaluate(() => window.__mite.kin);
  const dl2 = dep2?.states?.at(-1);
  check(dep2 && !dep2.error && Math.abs(dep2.targetMin - 90) < 1e-9 && Math.abs(dep2.targetMax - 90) < 1e-9 && dl2 && dl2.shapeRms < 0.25 && dl.shapeRms <= dl2.shapeRms + 0.01 && Math.abs(dl2.shapeRms - dl.shapeRms) < 0.06, `right angles deploy the minimal surface's web nearly alike, the design angles no worse (rms ${dl2?.shapeRms.toFixed(3)} vs ${dl?.shapeRms.toFixed(3)} with the design angles)`);
  await page.click('#ktarget [data-kt="design"]');
  await page.click('#drives [data-drive="flatten"]');
  await page.click('#kinrun'); await idle(300000);
  // record: the motion there and back, captured from the viewport and downloaded as a video
  {
    const canRecord = await page.evaluate(() => !document.getElementById('krecord').disabled);
    if (canRecord) {
      const dl = page.waitForEvent('download', { timeout: 120000 });
      await page.click('#krecord');
      const file = await dl;
      await page.waitForFunction(() => window.__mite.recording && window.__mite.recording.done, null, { timeout: 120000 });
      const rec = await page.evaluate(() => ({ ...window.__mite.recording, at: window.__mite.kinAt, states: window.__mite.kin.states.length, label: document.getElementById('krecord').textContent, bg: window.__mite.viewer.renderer.getClearAlpha() }));
      check(rec.bytes > 20000 && rec.frames > 2 * rec.states && rec.at === 0 && /\.(webm|mp4)$/.test(file.suggestedFilename()),
        `record downloads the motion there and back (${file.suggestedFilename()}, ${(rec.bytes / 1024).toFixed(0)} kB, ${rec.frames} frames for ${rec.states} states, ${rec.mime})`);
      check(rec.label === 'record' && rec.bg === 0, 'after recording the button and the transparent viewport are back');
    } else check(false, 'record button available (MediaRecorder in Chromium)');
  }

  // 9. the kit of the pressed web: strips, joints, a hub and a zip
  await page.click('#kitrun'); await idle(300000);
  const kit = await page.evaluate(() => window.__mite.kit);
  check(kit && !kit.error && kit.strips > 20 && kit.hubs === 1 && kit.sheets >= 1 && kit.zip.length > 1000 && kit.assemblySvg.startsWith('<svg'), `kit built (${kit?.error || `${kit?.strips} strips, ${kit?.joints} joints, ${kit?.hubs} hub, ${kit?.sheets} sheets`})`);
  check(kit && kit.flatness < 1e-3 && kit.slotMin > 0, `kit is flat with slots (${kit?.flatness?.toExponential(1)}, ${kit?.slotMin})`);
  // 10. nesting: every strip on the bed, the material use reported against the area bound; a small bed splits the long strips with laps clear of the joints
  check(kit && kit.tooLong === 0 && kit.sheets >= kit.areaBound && kit.utilisation > 0.3 && kit.utilisation < 0.95 && kit.lapClashes === 0, `kit nested (${kit?.nesting})`);
  const statsText = await page.$eval('#kit-stats', (e) => e.textContent);
  check(/material used \d+ %/.test(statsText), `the kit summary states the material use (${statsText.match(/material used [^·]*/)?.[0]})`);
  await page.fill('#ksheetw', '300'); await page.fill('#ksheeth', '200');
  await page.click('#kitrun'); await idle(300000);
  const kit2 = await page.evaluate(() => window.__mite.kit);
  check(kit2 && !kit2.error && kit2.tooLong === 0 && kit2.split > 0 && kit2.pieces > kit2.split && kit2.lapClashes === 0 && kit2.splice >= 20, `a 300 × 200 bed splits the long strips with laps between the joints (${kit2?.nesting})`);
  await page.click('#ksplit');
  await page.click('#kitrun'); await idle(300000);
  const kit3 = await page.evaluate(() => window.__mite.kit);
  check(kit3 && !kit3.error && kit3.split === 0 && kit3.tooLong > 0 && kit3.strips === kit2.strips, `with splitting off the long strips go on their own drawing (${kit3?.tooLong} of ${kit3?.strips})`);
  await page.click('#ksplit'); await page.fill('#ksheetw', '1000'); await page.fill('#ksheeth', '600');

  // 9. strain per state (José's priority 3, 2026-10-02): every state carries each lath's utilization, the envelope is
  //    their maximum over the motion, and the laths on screen wear the colour of the state shown, of the envelope, or
  //    of their family
  const env = await page.evaluate(() => {
    const k = window.__mite.kin, n = k.envelope.length;
    let maxErr = 0, stateOk = true;
    for (let l = 0; l < n; l++) {
      const m = Math.max(...k.states.map((s) => s.lathUtil[l]));
      maxErr = Math.max(maxErr, Math.abs(m - k.envelope[l]));
      if (k.states[k.envelopeState[l]].lathUtil[l] !== k.envelope[l]) stateOk = false;
    }
    const lens = k.states.every((s) => s.lathUtil.length === n && s.a.length + s.b.length === n);
    const buildable = k.envelope.filter((u) => u <= 1).length;
    return { n, laths: k.laths, maxErr, stateOk, lens, buildable, reported: k.buildableLaths, worst: k.worstLath, worstU: k.envelope[k.worstLath], peak: Math.max(...k.envelope), sources: [...new Set(k.envelopeSource)] };
  });
  check(env.n === env.laths && env.lens, `every state carries one utilization per lath (${env.n} laths)`);
  check(env.maxErr === 0 && env.stateOk, `envelope = max over the states, at its stated state (error ${env.maxErr})`);
  check(env.buildable === env.reported && env.worstU === env.peak, `buildable through the motion ${env.reported} / ${env.n}, worst lath ${env.worst} at ${env.peak?.toFixed(2)} (${env.sources.join(', ')})`);
  const colours = async () => page.evaluate(() => {
    const S = window.__mite, k = S.kin, st = k.states[S.kinShown], na = st.a.length, col = window.__miteUtilColour;
    let dState = 0, dEnv = 0, dFam = 0;
    for (const o of S.viewer.curveObjects) {
      const l = (o.family === 'A' ? 0 : na) + o.index, c = o.line.material.color;
      const d = (x) => Math.max(Math.abs(c.r - x[0]), Math.abs(c.g - x[1]), Math.abs(c.b - x[2]));
      const fam = c.clone().setHex(S.viewer.colour(o.role));   // the family's theme colour as three.js stores it (colour-managed)
      dState = Math.max(dState, d(col(st.lathUtil[l]))); dEnv = Math.max(dEnv, d(col(k.envelope[l]))); dFam = Math.max(dFam, d([fam.r, fam.g, fam.b]));
    }
    return { dState, dEnv, dFam, legend: document.getElementById('ulegend').classList.contains('hidden') ? '' : document.getElementById('ulegend-title').textContent, bar: document.getElementById('ulegend-bar').getBoundingClientRect().width, shown: S.kinShown };
  });
  await page.$eval('#kfold', (e) => { e.value = 0; e.dispatchEvent(new Event('input')); });
  const c0 = await colours();
  check(c0.shown === 0 && c0.dState < 1e-6 && /fold 0\.00/.test(c0.legend), `fold 0: laths coloured by their strain in that state (Δ ${c0.dState.toExponential(1)}, legend "${c0.legend}")`);
  check(c0.bar >= 100, `the colour bar of the legend is a bar, not a swatch (${c0.bar.toFixed(0)} px wide)`);
  await page.click('#kcolour [data-kc=envelope]');
  const c1 = await colours();
  check(c1.dEnv < 1e-6 && /envelope/.test(c1.legend), `envelope colouring (Δ ${c1.dEnv.toExponential(1)}, legend "${c1.legend}")`);
  await page.click('#kcolour [data-kc=off]');
  const c2 = await colours();
  check(c2.dFam < 1e-6 && c2.legend === '', 'family colours back, legend hidden');
  await page.click('#kcolour [data-kc=state]');
  const plot = await page.evaluate(() => ({ p: window.__mite.kinPlot, cap: document.getElementById('kin-caption').textContent }));
  check(plot.p?.elastic && plot.p.uMax >= 1.2 && /strain energy/.test(plot.cap), `energy diagram drawn (utilization axis 0 … ${plot.p?.uMax?.toFixed(2)}, Π up to ${plot.p?.eMax?.toFixed(1)} J)`);
  // the hub's six rays end on two bolted plates (the Kit block's default): a plate per hub, rays at angles that do not move while deploying
  check(kit && kit.plates === 1 && kit.plateDiameter > 0 && kit.plateAngleDrift < 1 && kit.platelessHubs === 0 && kit.zip.length > 1000,
    `kit hub plate (${kit?.plates} plate set, Ø ${kit?.plateDiameter?.toFixed(4)} model units, rays move ${kit?.plateAngleDrift?.toExponential(1)}°${kit?.plateCramped ? ', cramped' : ''})`);

  // 10. the design in the address: what is on screen comes back from the link, hostile values do not get in
  {
  const open = async (hash) => {
    const p = await browser.newPage({ viewport: { width: 1280, height: 800 } });
    p.on('pageerror', (e) => errors.push(e.message));
    await p.goto(`${base}/index.html?v=${Date.now()}${hash}`);
    await p.waitForFunction(() => window.__mite?.netData && document.getElementById('busy').classList.contains('hidden'), null, { timeout: 180000 });
    return p;
  };
  const design = (p) => p.evaluate(() => { const s = window.__mite, v = (id) => document.getElementById(id); return { shape: s.shape, c: s.params[0], net: s.net, layout: s.layout, seed: s.seed, spacing: v('spacing').value, width: v('width').value,
    util: v('colorutil').checked, laths: s.netData.countA + s.netData.countB, cam: s.viewer.getCamera().map((x) => +x.toFixed(1)).join(), hash: location.hash }; });
  const d0 = await open('');
  check((await design(d0)).hash === '', 'a plain visit keeps a plain address');
  await d0.click('#shape-current'); await d0.click('#shape-list [data-shape=catenoid]');
  await d0.click('#layouts [data-layout="1"]');
  await d0.$eval('#spacing', (e) => { e.value = 6; e.dispatchEvent(new Event('input', { bubbles: true })); e.dispatchEvent(new Event('change', { bubbles: true })); });
  await d0.check('#colorutil'); await d0.click('.cam [data-view=top]');
  await d0.mouse.move(500, 400); await d0.mouse.down(); await d0.mouse.move(560, 430, { steps: 4 }); await d0.mouse.up();
  await d0.waitForFunction(() => /cam=/.test(location.hash) && /colorutil=1/.test(location.hash), null, { timeout: 60000 }).catch(() => {});
  await d0.waitForTimeout(1500);
  const sent = await design(d0), d1 = await open(sent.hash), got = await design(d1);
  check(sent.shape === 'catenoid' && sent.layout === 1 && sent.spacing === '6' && JSON.stringify({ ...sent, cam: 0 }) === JSON.stringify({ ...got, cam: 0 }), `a shared link opens the same design (${sent.hash}: ${sent.laths} → ${got.laths} laths)`);
  const camOff = Math.max(...sent.cam.split(',').map((x, i) => Math.abs(x - got.cam.split(',')[i])));
  check(camOff < 0.25, `and the same view (camera within ${camOff.toFixed(2)})`);
  await d1.close();
  const bad = await open('#s=__proto__&p=1e99,NaN&n=<img>&l=99&seed=-5&width=1e9&spacing=abc&symmetry=77&cam=1,2&c=1');
  const b0 = await design(bad);
  check(b0.shape === 'saddle' && b0.net === 'asymptotic' && b0.layout === 3 && b0.seed === -1 && b0.width === '400' && b0.spacing === '4' && b0.laths > 0, `a broken or hostile address falls back to sane values (${JSON.stringify(b0).slice(0, 120)}…)`);
  await bad.close();
  for (const cam of ['0,0,0,0,0,0', '9000,9000,9000,0,0,0']) {
    const lost = await open('#cam=' + cam);
    const d = await lost.evaluate(() => { const c = window.__mite.viewer.getCamera(); return Math.hypot(c[0] - c[3], c[1] - c[4], c[2] - c[5]) / window.__mite.size; });
    check(d > 0.3 && d < 5, `a link whose view shows nothing (cam=${cam}) opens on the fitted view (${d.toFixed(2)} sizes away)`);
    await lost.close();
  }
  const own = await open('');
  await own.setInputFiles('#file', { name: 'own.obj', mimeType: 'text/plain', buffer: Buffer.from('v 0 0 0\nv 1 0 .2\nv 2 0 0\nv 0 1 .2\nv 1 1 -.2\nv 2 1 .2\nv 0 2 0\nv 1 2 .2\nv 2 2 0\nf 1 2 5 4\nf 2 3 6 5\nf 4 5 8 7\nf 5 6 9 8\n') });
  await own.waitForFunction(() => window.__mite.shape === 'file' && !window.__mite.loading && window.__mite.busy <= 0, null, { timeout: 60000 });
  await own.waitForFunction(() => !document.querySelector('#examples .on'), null, { timeout: 20000 }).catch(() => {});
  check(await own.$$eval('#examples .on', (b) => b.length) === 0 && (await own.evaluate(() => location.hash)) === '', 'on your own mesh no example is marked as open and the address stays plain');
  await own.close();
  // 11. every example opens and traces
  for (let i = 0; i < await d0.$$eval('#examples button', (b) => b.length); i++) {
    await d0.click(`#examples button:nth-child(${i + 1})`);
    await d0.waitForTimeout(300);
    await d0.waitForFunction(() => window.__mite.netData && !window.__mite.loading && document.getElementById('busy').classList.contains('hidden'), null, { timeout: 180000 });
    const ex = await d0.evaluate((k) => { const b = document.querySelectorAll('#examples button')[k]; return { name: b.textContent, on: b.classList.contains('on'), laths: window.__mite.netData.countA + window.__mite.netData.countB, shape: window.__mite.shape, warn: document.getElementById('net-warn').textContent }; }, i);
    check(ex.on && ex.laths > 0, `example "${ex.name}" opens (${ex.shape}, ${ex.laths} laths)`);
  }
  // the viewer frees what it replaces: the same designs again leave no more geometry on the graphics card
  const settle = async () => { await d0.waitForTimeout(400); await d0.waitForFunction(() => window.__mite.netData && !window.__mite.loading && window.__mite.busy <= 0, null, { timeout: 120000 }); await d0.waitForTimeout(500); };
  const round = async () => {
    for (const hash of ['#s=loft', '#s=dome&n=chebyshev&count=10', '#s=wave&n=conjugate', '#s=saddle']) { await d0.evaluate((h) => { location.hash = h; }, hash); await settle(); }
    return d0.evaluate(() => window.__mite.viewer.renderer.info.memory.geometries);
  };
  const kept = [await round(), await round(), await round()];
  check(kept[2] === kept[0], `opening the same designs again leaks no geometry (${kept.join(' → ')})`);
  // 12. the section bar goes to a block and names the one in view
  await d0.click('#sections [data-to=kinetics-block]'); await d0.waitForTimeout(1200);
  const nav = await d0.evaluate(() => ({ on: document.querySelector('#sections .on')?.textContent, gap: document.getElementById('kinetics-block').getBoundingClientRect().top - document.getElementById('sections').getBoundingClientRect().bottom, n: document.querySelectorAll('#sections button').length }));
  check(nav.on === 'Kinetics' && Math.abs(nav.gap) < 12 && nav.n === 9, `the section bar jumps to Kinetics and marks it (${nav.n} sections, ${nav.gap.toFixed(0)} px under the bar)`);
  await d0.close();
  // 13. phone: nothing overlaps or overflows, the model stays on screen, press and hold moves the seed
  const phone = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
  const ph = await phone.newPage(); ph.on('pageerror', (e) => errors.push(e.message));
  await ph.goto(`${base}/index.html?v=${Date.now()}`);
  await ph.waitForFunction(() => window.__mite?.netData && document.getElementById('busy').classList.contains('hidden'), null, { timeout: 180000 });
  const lay = await ph.evaluate(() => {
    const r = (q) => document.querySelector(q).getBoundingClientRect(), hit = (a, b) => a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;
    return { over: document.documentElement.scrollWidth - innerWidth, hud: hit(r('.hud-tl'), r('.hud-tr')), cam: hit(r('.cam'), r('.hint.touch')), head: document.querySelector('.top').scrollHeight, touch: r('.hint.touch').height > 0 && r('.hint.mouse').height === 0 };
  });
  check(lay.over <= 0 && !lay.hud && !lay.cam && lay.head <= 45 && lay.touch, `phone: no overflow, no overlapping labels, touch hints (${JSON.stringify(lay)})`);
  const cdp = await phone.newCDPSession(ph);
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x: 235, y: 235 }] });
  await ph.waitForTimeout(800);
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  await ph.waitForFunction(() => window.__mite.seed >= 0, null, { timeout: 20000 }).catch(() => {});
  check((await ph.evaluate(() => window.__mite.seed)) >= 0, 'phone: press and hold on the surface moves the seed');
  await ph.evaluate(() => document.getElementById('kit-block').scrollIntoView()); await ph.waitForTimeout(500);
  const st2 = await ph.evaluate(() => { const r = document.getElementById('stage').getBoundingClientRect(); return { top: r.top, h: r.height, on: document.querySelector('#sections .on')?.textContent }; });
  check(Math.abs(st2.top) < 1 && st2.h > 300 && st2.on === 'Kit', `phone: the model stays on screen while the controls scroll (${JSON.stringify(st2)})`);
  await phone.close();
  }

  // 14. undo and redo: every kind of change comes back, the view stays, own meshes and picked supports too
  {
  const up = await browser.newPage({ viewport: { width: 1280, height: 800 } });
  up.on('pageerror', (e) => errors.push(e.message));
  // idle: nothing computing, the address written, and the view at rest (it glides on after a drag, by frames and not by time: a slow runner takes seconds)
  const idle = async () => {
    await up.waitForTimeout(500);
    await up.waitForFunction(() => {
      const s = window.__mite, cam = s.viewer.getCamera(), last = window.__lastCam;
      window.__lastCam = cam;
      return !s.loading && s.busy <= 0 && !s.addressDue && !!last && cam.every((x, i) => Math.abs(x - last[i]) < 1e-4);
    }, null, { timeout: 120000 });
  };
  const slide = (id, v) => up.$eval(id, (e, x) => { e.value = x; e.dispatchEvent(new Event('input', { bubbles: true })); e.dispatchEvent(new Event('change', { bubbles: true })); }, v);
  const now = () => up.evaluate(() => { const s = window.__mite, v = (id) => document.getElementById(id); return { text: location.hash.slice(1).replace(/&?cam=[^&]*/, ''), shape: s.shape, seed: s.seed, spacing: v('spacing').value, laths: s.netData ? s.netData.countA + s.netData.countB : 0, picked: s.picked.length, supports: v('supports').value, undo: v('undo').disabled ? '' : v('undo').title, redo: v('redo').disabled ? '' : v('redo').title, said: v('said').textContent, verts: s.stats.vertices }; });
  const view = () => up.evaluate(() => window.__mite.viewer.getCamera());
  const apart = (a, b) => Math.max(...a.map((x, i) => Math.abs(x - b[i])));
  await up.goto(`${base}/index.html?v=${Date.now()}`);
  await up.waitForFunction(() => window.__mite?.netData, null, { timeout: 180000 }); await idle();
  const u0 = await now();
  check(!u0.undo && !u0.redo, 'nothing to undo on a fresh page');
  await up.mouse.move(700, 250); await up.mouse.down(); await up.mouse.move(790, 300, { steps: 5 }); await up.mouse.up(); await idle(); await idle();
  const turned = await view();
  check(!(await now()).undo, 'turning the view is not a step');
  await slide('#shape-params input', 2.6); await idle();
  check(apart(turned, await view()) < 0.02, 'a new size of the same surface keeps the view you turned to');
  await slide('#spacing', 6); await idle();
  const u2 = await now();
  check(u2.laths < u0.laths && /^Undo: spacing \(/.test(u2.undo), `the button names what it takes back ("${u2.undo}")`);
  await up.keyboard.down('Shift'); await up.mouse.click(480, 420); await up.keyboard.up('Shift'); await idle();
  const u3 = await now();
  await up.keyboard.press('Control+z'); await idle();
  const back = await now();
  check(u3.seed >= 0 && back.seed === -1 && back.laths === u2.laths && back.text === u2.text, `Ctrl+Z brings the seed back (${u3.seed} → auto, ${back.laths} laths)`);
  check(back.said === 'Undone: seed' && apart(turned, await view()) < 0.02, `undo says what it did ("${back.said}") and keeps the view`);
  await up.click('#undo'); await up.click('#undo'); await idle(); // two at once: the second overtakes the first
  const start = await now();
  check(start.text === u0.text && start.laths === u0.laths && start.verts === u0.verts && !start.undo, `back to the first design (${start.laths} laths)`);
  for (const k of ['Control+Shift+z', 'Control+y', 'Control+y']) await up.keyboard.press(k);
  await idle();
  const again = await now();
  check(again.text === u3.text && again.seed === u3.seed && again.laths === u3.laths && !again.redo, `redo replays all three (${again.text})`);
  await up.keyboard.press('Control+z'); await idle(); await up.click('#modes [data-mode=K]'); await idle();
  check(!(await now()).redo && /^Undo: analysis/.test((await now()).undo), 'a new change ends the redo');
  await up.focus('#width'); for (let i = 0; i < 4; i++) await up.keyboard.press('ArrowRight'); await idle();
  await up.keyboard.press('Control+z'); await idle();
  check(await up.$eval('#width', (e) => e.value) === '60', 'four presses of an arrow key on a slider are one step');
  await up.focus('#defscale'); const typed = (await now()).text; await up.keyboard.press('Control+z'); await idle();
  check((await now()).text === typed, 'Ctrl+Z in a number field leaves the design alone');
  await up.evaluate(() => document.activeElement.blur());
  // picked supports: a node picked in the viewport, then lost to another setting
  await up.selectOption('#supports', 'picked'); await up.click('#pick');
  const end = await up.evaluate(() => { const s = window.__mite, p = s.viewer.center.clone().fromArray(s.netData.a[Math.floor(s.netData.a.length / 2)][0]).project(s.viewer.camera), r = document.getElementById('gl').getBoundingClientRect(); return [r.left + (p.x + 1) / 2 * r.width, r.top + (1 - p.y) / 2 * r.height]; });
  for (const d of [[3, 0], [-3, 0], [0, 3], [0, -3], [8, 0], [-8, 0], [0, 8], [0, -8]]) { if ((await now()).picked) break; await up.mouse.click(end[0] + d[0], end[1] + d[1]); await up.waitForTimeout(100); }
  await idle();
  const p1 = await now();
  await slide('#res', 32); await idle(); const p2 = await now();
  await up.click('#undo'); await idle(); const p3 = await now();
  check(p1.picked === 1 && p2.picked === 0 && p3.picked === 1 && p3.supports === 'picked', `picked supports come back (${p1.picked} → ${p2.picked} → ${p3.picked})`);
  // the visitor's own mesh, left for an example by mistake
  await up.setInputFiles('#file', { name: 'own.obj', mimeType: 'text/plain', buffer: Buffer.from('v 0 0 0\nv 1 0 .2\nv 2 0 0\nv 0 1 .2\nv 1 1 -.2\nv 2 1 .2\nv 0 2 0\nv 1 2 .2\nv 2 2 0\nf 1 2 5 4\nf 2 3 6 5\nf 4 5 8 7\nf 5 6 9 8\n') });
  await up.waitForFunction(() => window.__mite.shape === 'file'); await idle();
  await up.click('#examples button:nth-child(2)'); await idle();
  const e1 = await now(); await up.click('#undo'); await idle(); const e2 = await now();
  check(e1.shape === 'catenoid' && e2.shape === 'file' && e2.verts === 9 && e2.text === '', `your own mesh comes back after an example (${e2.shape}, ${e2.verts} vertices), and stays out of the address`);
  await up.close();
  }

  // 15. one result at a time: each takes the others off the model, the legend belongs to the colours, and the switch brings them back
  {
  const rs = await browser.newPage({ viewport: { width: 1280, height: 800 }, reducedMotion: 'reduce' });
  rs.on('pageerror', (e) => errors.push(e.message));
  const idle = () => rs.waitForFunction(() => { const s = window.__mite; return s?.netData && !s.loading && s.busy <= 0; }, null, { timeout: 300000 });
  const seen = () => rs.evaluate(() => {
    const s = window.__mite, v = s.viewer, col = window.__miteUtilColour, of = { net: s.lathUtil, structure: s.frame?.lathUtilization, motion: s.kin?.states[s.kinShown].lathUtil }[s.show];
    const na = v.curveObjects.filter((o) => o.family === 'A').length;
    let off = 0; // how far the colours drawn are from the ones of the result shown
    if (of) for (const o of v.curveObjects) { const c = o.line.material.color, x = col(of[(o.family === 'A' ? 0 : na) + o.index]); if (o !== v.selected) off = Math.max(off, Math.abs(c.r - x[0]), Math.abs(c.g - x[1]), Math.abs(c.b - x[2])); }
    const tags = [...new Set(v.overlayGroup.children.filter((c) => c.visible).map((c) => c.userData.tag))];
    const kinds = tags.map((t) => /^piece|^cuts$|^notches$/.test(t) ? 'pieces' : /^supports$|^deformed$/.test(t) ? 'structure' : t === 'design' ? 'motion' : /^crossings$|^ends$|^sweepAll$|^panels/.test(t) ? 'net' : null).filter(Boolean);
    const u = document.getElementById('ulegend');
    return { show: s.show, layers: [...new Set(kinds)].join(), off, curves: v.curveObjects.filter((o) => o.line.visible).length, legend: u.classList.contains('hidden') ? '' : document.getElementById('ulegend-title').textContent,
      switch: document.getElementById('shown').classList.contains('hidden') ? '' : [...document.querySelectorAll('#shown button:not(.hidden)')].map((b) => b.textContent + (b.getAttribute('aria-pressed') === 'true' ? '*' : '')).join(' '), opacity: v.mesh.material.opacity };
  });
  const tell = (x) => `${x.switch || 'no switch'}; layers ${x.layers || 'none'}; legend "${x.legend}"`;
  await rs.goto(`${base}/index.html?v=${Date.now()}#crossings=1&colorutil=1&spacing=8`); await idle();
  const r0 = await seen();
  check(r0.switch === '' && r0.layers === 'net' && r0.off < 1e-6 && /strain/.test(r0.legend), `no result, no switch (${tell(r0)})`);
  await rs.click('#piecesrun'); await idle(); const r1 = await seen();
  check(r1.switch === 'net pieces*' && r1.layers === 'pieces' && r1.curves === 0 && r1.legend === '', `pieces alone on the model (${tell(r1)})`);
  await rs.click('#frame'); await idle(); const r2 = await seen();
  check(r2.switch === 'net pieces structure*' && r2.layers === 'structure' && r2.curves === r0.curves && r2.off < 1e-6 && /stress/.test(r2.legend), `structure: the laths carry the stress the legend names (${tell(r2)}, Δ ${r2.off.toExponential(1)})`);
  await rs.click('#drives [data-drive=deploy]'); await rs.click('#kinrun'); await idle(); const r3 = await seen();
  check(r3.switch === 'net pieces structure motion*' && r3.layers === 'motion' && r3.off < 1e-6 && /fold/.test(r3.legend) && r3.opacity < 0.2, `motion alone, with its dashed design (${tell(r3)})`);
  await rs.uncheck('#famA'); await rs.$eval('#kfold', (e) => { e.value = 2; e.dispatchEvent(new Event('input', { bubbles: true })); });
  const r4 = await seen(); await rs.check('#famA');
  check(r4.show === 'motion' && r4.curves > 0 && r4.curves < r3.curves, `a hidden family stays hidden along the motion (${r4.curves} of ${r3.curves} laths)`);
  const back = {};
  for (const k of ['pieces', 'structure', 'motion', 'net']) { await rs.click(`#shown [data-show=${k}]`); back[k] = await seen(); }
  check(Object.entries(back).every(([k, x]) => x.show === k && x.layers === k && x.off < 1e-6) && back.net.legend === r0.legend && back.net.opacity === r0.opacity && back.net.curves === r0.curves, `the switch brings each back without solving again (${Object.values(back).map((x) => x.layers).join(' → ')})`);
  await rs.click('#shown [data-show=structure]'); await rs.uncheck('#crossings');
  check((await seen()).show === 'net', 'a setting of the net shows the net');
  await rs.check('#diagonals'); await idle();
  const r5 = await seen();
  const waits = await rs.evaluate(() => { const s = window.__mite; return !s.pieces && !s.frame && !s.kin && [...document.querySelectorAll('#shown button.old')].map((b) => b.dataset.show).join(); });
  check(r5.show === 'net' && r5.layers === '' && waits === 'pieces,structure,motion' && (await rs.$eval('#frame-stats', (e) => e.textContent)) === '' && await rs.$eval('#kin-result', (e) => e.classList.contains('hidden')), `other laths, and the old results are gone, each marked on its switch (${tell(r5)})`);
  await rs.close();
  }

  // 16. results follow the settings they were solved with: at once when that is quick, else they say that they are old
  {
  const fs = await browser.newPage({ viewport: { width: 1280, height: 800 }, reducedMotion: 'reduce' });
  fs.on('pageerror', (e) => errors.push(e.message));
  const idle = () => fs.waitForFunction(() => { const s = window.__mite; return s?.netData && !s.loading && s.busy <= 0; }, null, { timeout: 300000 });
  const set = async (id, v) => { await fs.$eval(id, (e, x) => { e.value = x; e.dispatchEvent(new Event('input', { bubbles: true })); e.dispatchEvent(new Event('change', { bubbles: true })); }, v); await idle(); };
  const live = (ms) => fs.evaluate((x) => { window.__mite.liveMs = x; }, ms); // how fast the machine is does not decide the check
  const read = () => fs.evaluate(() => {
    const s = window.__mite, t = (id) => document.getElementById(id).textContent, old = {};
    for (const k of ['pieces', 'structure', 'motion', 'kit']) old[k] = t(`${k}-old`) !== '';
    return { show: s.show, old: Object.keys(old).filter((k) => old[k]).join(), marks: [...document.querySelectorAll('#shown button.old')].map((b) => b.dataset.show).join(), util: s.frame?.maxUtilization, frame: t('frame-stats'), motion: t('kin-stats'), net: t('net-stats'),
      legend: t('ulegend-title'), legendOld: !document.getElementById('ulegend-old').classList.contains('hidden'), boards: s.pieces?.boards, fold: s.kinShown, states: s.kin?.states.length, zip: !document.getElementById('kitzip').disabled, note: t('structure-old') };
  });
  await fs.goto(`${base}/index.html?v=${Date.now()}#spacing=8`); await idle(); await live(1e9);
  await fs.click('#frame'); await idle(); const f0 = await read();
  await set('#thick', 40); const f1 = await read();
  check(f0.old === '' && f1.old === '' && f1.show === 'structure' && f1.util < 0.5 * f0.util && f1.frame !== f0.frame && f1.legend.includes(f1.util.toFixed(2)), `thicker laths, and the structure on the model follows (utilization ${f0.util.toFixed(1)} → ${f1.util.toFixed(1)}, legend "${f1.legend}")`);
  await set('#area', 2); const f2 = await read();
  check(f2.util > 1.5 * f1.util && f2.old === '', `a heavier load is solved at once (${f1.util.toFixed(1)} → ${f2.util.toFixed(1)})`);

  await fs.click('#piecesrun'); await idle(); await fs.click('#kinrun'); await idle(); await fs.click('#kitrun'); await idle();
  await set('#kfold', 2); await live(0);
  const m0 = await read(); await set('#span', 24); const m1 = await read();
  check(m0.old === '' && m0.zip && m1.old === 'pieces,structure,motion,kit' && m1.marks === 'pieces,structure,motion' && m1.legendOld && !m1.zip, `a slow machine: another span marks every result out of date, and no kit is downloaded for it (${m1.old}; "${m1.note}")`);
  check(m1.util === m0.util && m1.motion === m0.motion && m1.net !== m0.net, 'an old result keeps the figures it was solved with; the net reads the new span');
  await set('#span', await fs.$eval('#span', (e) => e.defaultValue)); const m2 = await read();
  check(m2.old === '' && m2.marks === '' && m2.zip && !m2.legendOld, 'back at the old span nothing is out of date');

  await set('#span', 24); await live(1e9); await fs.click('#shown [data-show=motion]'); await idle(); const m3 = await read();
  check(m3.show === 'motion' && m3.old === 'pieces,structure,kit' && m3.fold === 2 && m3.motion !== m0.motion, `the result that is opened is brought up to date, at the fold it stood at (${m3.old} still old, fold state ${m3.fold} of ${m3.states})`);
  await set('#pstock', 3); const m4 = await read();
  check(m4.show === 'pieces' && m4.old === 'structure,kit' && m4.boards > m0.boards, `a setting of the pieces shows them, cut again (${m0.boards} → ${m4.boards} boards)`);
  await set('#ksheetw', 800); const m5 = await read();
  check(m5.show === 'pieces' && m5.old === 'structure' && m5.zip, 'a setting of the kit builds it again and leaves the model alone');
  await fs.click('#frame'); await idle(); const m6 = await read();
  check(m6.show === 'structure' && m6.old === '', 'the button brings the last one up to date');
  await fs.close();
  }

  // 17. exports: true sizes, what the model shows, and a picture that can be read on its own
  {
  const xs = await browser.newPage({ viewport: { width: 1280, height: 800 }, acceptDownloads: true, reducedMotion: 'reduce' });
  xs.on('pageerror', (e) => errors.push(e.message));
  const idle = () => xs.waitForFunction(() => { const s = window.__mite; return s?.netData && !s.loading && s.busy <= 0; }, null, { timeout: 300000 });
  const get = async (id) => { const w = xs.waitForEvent('download', { timeout: 120000 }); await xs.click(id); const d = await w; return { name: d.suggestedFilename(), bytes: require('fs').readFileSync(await d.path()) }; };
  const dxf = (b) => { // layers and points of the polylines, read back as code / value pairs
    const t = b.toString().split('\r\n'), n = {}, x = []; let kind = '';
    for (let i = 0; i + 1 < t.length; i += 2) { const [c, v] = [+t[i], t[i + 1]]; if (c === 0) kind = v; if (c === 8 && kind === 'POLYLINE') n[v] = (n[v] || 0) + 1; if (c === 10 && kind === 'VERTEX') x.push(+v); }
    return { n, dx: Math.max(...x) - Math.min(...x), units: +t[t.indexOf('$INSUNITS') + 2] };
  };
  await xs.goto(`${base}/index.html?v=${Date.now()}#spacing=8&width=80`); await idle();
  const want = await xs.evaluate(() => { const s = window.__mite; return { a: s.netData.countA, b: s.netData.countB }; });
  const c0 = await get('#dl-dxf'), d0x = dxf(c0.bytes);
  check(d0x.n.A === want.a && d0x.n.B === want.b && d0x.units === 6 && d0x.dx > 9.5 && d0x.dx < 10.01, `the net as DXF: ${d0x.n.A} A and ${d0x.n.B} B polylines on their layers, ${d0x.dx.toFixed(2)} m wide at a span of 10 m (${c0.name})`);
  const mesh = (await get('#dl-mesh')).bytes.toString().split('\n').filter((l) => l.startsWith('v ')).map((l) => +l.split(' ')[1]);
  check(Math.abs(Math.max(...mesh) - Math.min(...mesh) - 10) < 1e-3, 'the mesh file has the same metres');

  const all = await get('#dl-pattern'), svg = all.bytes.toString();
  const strips = [...svg.matchAll(/<text[^>]*>([ABG]) #(\d+) · (\d+) mm<\/text>\s*<polygon points="([^"]+)"/g)].map((m) => { const p = m[4].split(' ').map((q) => q.split(',').map(Number)); return { mm: +m[3], long: Math.max(...p.map((q) => q[0])) - Math.min(...p.map((q) => q[0])), end: Math.hypot(p[0][0] - p[p.length - 1][0], p[0][1] - p[p.length - 1][1]), y0: Math.min(...p.map((q) => q[1])), y1: Math.max(...p.map((q) => q[1])) }; });
  const upright = strips.every((s) => Math.abs(s.long - s.mm) < 0.02 * s.mm), wide = strips.every((s) => Math.abs(s.end - 80) < 1), apart = strips.every((s, i) => !i || s.y0 > strips[i - 1].y1 + 5);
  check(strips.length === want.a + want.b && upright && wide && apart && Math.max(...strips.map((s) => s.mm)) > 5000, `every lath as a strip at 1 : 1 (${strips.length} strips, up to ${Math.max(...strips.map((s) => s.mm))} mm long, ${strips[0]?.end.toFixed(1)} mm wide, none on another)`);
  await xs.evaluate(() => { const s = window.__mite; s.viewer.onPickCurve(s.viewer.curveObjects.find((o) => o.family === 'B' && o.index === 1)); });
  const one = await get('#dl-pattern');
  check(/pattern-B1\.svg$/.test(one.name) && (one.bytes.toString().match(/<polygon/g) || []).length === 1, `a selected lath gives its own pattern (${one.name})`);
  await xs.evaluate(() => window.__mite.viewer.onPickCurve(null));

  const size = (b) => [b.readUInt32BE(16), b.readUInt32BE(20)], stage = await xs.$eval('#gl', (e) => [e.clientWidth, e.clientHeight]);
  const plain = size((await get('#dl-png')).bytes);
  await xs.click('#frame'); await idle();
  const shot = await get('#dl-png'), lit = size(shot.bytes);
  check(plain[0] >= 2400 && plain[1] / plain[0] > stage[1] / stage[0] + 0.02 && lit[1] > plain[1] + 60, `the picture is sharper than the screen and carries its caption and colour bar (${plain.join(' × ')}, with the stress ${lit.join(' × ')})`);
  check(await xs.evaluate(() => { const v = window.__mite.viewer; return v.renderer.getPixelRatio() === Math.min(2, devicePixelRatio); }), 'the screen keeps its own resolution afterwards');

  await xs.check('#diagonals'); await idle();
  const g = dxf((await get('#dl-dxf')).bytes); await xs.uncheck('#famB'); const h = dxf((await get('#dl-dxf')).bytes); await xs.check('#famB');
  check(g.n.G > 0 && g.n.B === want.b && !h.n.B && h.n.G === g.n.G, `the geodesic family is in the file, a hidden family is not (${JSON.stringify(g.n)} → ${JSON.stringify(h.n)})`);
  await xs.uncheck('#diagonals'); await idle(); await xs.click('#kinrun'); await idle();
  const flat = await get('#dl-curves'), z = flat.bytes.toString().split('\n').filter((l) => l.startsWith('v ')).map((l) => +l.split(' ')[3]);
  check(/fold-1\.00\.obj$/.test(flat.name) && Math.max(...z) - Math.min(...z) < 0.2 && z.length > 0, `the motion is saved at the fold on the model (${flat.name}, ${(Math.max(...z) - Math.min(...z)).toFixed(3)} m high)`);
  await xs.click('#nets [data-net=none]');
  check(await xs.evaluate(() => ['dl-curves', 'dl-dxf', 'dl-pattern'].every((id) => document.getElementById(id).disabled) && !document.getElementById('dl-mesh').disabled), 'without a net there are no curves or patterns to save');
  await xs.close();
  }

  // 18. without a mouse: names for every control, chip groups and the shape list by arrow key, the model turned and its laths picked by key, and text that can be read
  {
  const kb = await browser.newPage({ viewport: { width: 1280, height: 800 } });
  kb.on('pageerror', (e) => errors.push(e.message));
  const idle = () => kb.waitForFunction(() => { const s = window.__mite; return s?.netData && !s.loading && s.busy <= 0; }, null, { timeout: 300000 });
  const press = async (...keys) => { for (const k of keys) await kb.keyboard.press(k); };
  const focus = () => kb.evaluate(() => { const e = document.activeElement; return e.id || e.dataset.net || e.dataset.shape || e.textContent; });
  await kb.goto(`${base}/index.html?v=${Date.now()}#spacing=8`); await idle();

  const unnamed = await kb.evaluate(() => [...document.querySelectorAll('input:not([type=file]), select, button, canvas, [role=radiogroup]')].filter((e) => !(e.getAttribute('aria-label') || e.labels?.length || (e.tagName === 'BUTTON' && e.textContent.trim()))).map((e) => e.id || e.outerHTML.slice(0, 60)));
  check(unnamed.length === 0, `every control and drawing has a name (${unnamed.join(', ') || 'none without'})`);
  const thin = [];
  for (const theme of ['light', 'dark']) {
    thin.push(...await kb.evaluate((t) => {
      const css = getComputedStyle(document.documentElement), lum = (n) => { const h = css.getPropertyValue(n).trim(); const [r, g, b] = [1, 3, 5].map((i) => { const c = parseInt(h.slice(i, i + 2), 16) / 255; return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4; }); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
      const out = [];
      for (const ink of ['--ink', '--muted-text', '--faint-text', '--ok-text', '--warn-text']) for (const paper of ['--bg', '--surface']) { const a = lum(ink), b = lum(paper), c = (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05); if (!(c >= 4.5)) out.push(`${t} ${ink} on ${paper} ${c.toFixed(2)}`); }
      return out;
    }, theme));
    await kb.click('#theme');
  }
  // the palette's own greys, red and green are for lines, marks and fills: no rule colours text with them
  thin.push(...await kb.evaluate(() => {
    const out = [], walk = (rules) => { for (const r of rules) { if (r.style && /var\(--(muted|faint|ok|warn)\)/.test(r.style.getPropertyValue('color'))) out.push(r.selectorText); if (r.cssRules) walk(r.cssRules); } };
    for (const s of document.styleSheets) walk(s.cssRules);
    return out;
  }));
  check(thin.length === 0, `text stands out 4.5 : 1 or more in both themes (${thin.join(', ') || 'all'})`);

  const radios = () => kb.$$eval('#nets [role=radio]', (b) => ({ checked: b.filter((x) => x.getAttribute('aria-checked') === 'true').map((x) => x.dataset.net).join(), stops: b.filter((x) => x.tabIndex === 0).map((x) => x.dataset.net).join() }));
  const n0 = await radios(); await kb.focus('#nets [data-net=asymptotic]'); await press('ArrowRight', 'ArrowRight');
  const at = await focus(), n1 = await radios(); await press('Space'); await idle(); const n2 = await radios();
  check(n0.checked === 'asymptotic' && n0.stops === 'asymptotic' && at === 'geodesic' && n1.checked === 'asymptotic' && n2.checked === 'geodesic' && n2.stops === 'geodesic' && await kb.evaluate(() => window.__mite.net === 'geodesic'), `the net chips are one stop: the arrows pass over them, Space chooses (${n0.checked} → ${n2.checked})`);

  await kb.focus('#shape-current'); await press('Enter'); const s0 = await focus(); await press('ArrowDown'); const s1 = await focus(); await press('Escape'); const s2 = await focus();
  await press('Enter', 'ArrowDown', 'Enter'); await idle();
  check(s0 === 'saddle' && s1 !== 'saddle' && s2 === 'shape-current' && await focus() === 'shape-current' && await kb.evaluate((k) => window.__mite.shape === k, s1), `the shape list opens at the shape in use and is chosen from by key (${s0} → ${s1})`);
  await kb.focus('#sections [data-to=structure-block]'); await press('Enter', 'Tab');
  check(await focus() === 'supports', 'after a section is opened by key, Tab goes to its first control');

  await kb.goto(`${base}/index.html?v=${Date.now()}#spacing=8`); await idle(); await kb.focus('#gl');
  const cam = () => kb.evaluate(() => window.__mite.viewer.getCamera());
  const eye = (c) => { const o = [0, 1, 2].map((i) => c[i] - c[i + 3]), r = Math.hypot(...o); return { az: Math.atan2(o[1], o[0]) * 180 / Math.PI, up: Math.asin(o[2] / r) * 180 / Math.PI, r, at: c.slice(3) }; };
  const e0 = eye(await cam()); await press('ArrowRight'); const e1 = eye(await cam()); await press('ArrowUp'); const e2 = eye(await cam()); await press('+'); const e3 = eye(await cam()); await press('Shift+ArrowRight'); const e4 = eye(await cam());
  const near = (a, b) => Math.abs(a - b) < 0.1;
  check(near(e1.az - e0.az, 10) && near(e2.up - e1.up, 10) && near(e1.r, e0.r) && near(e3.r / e2.r, 1 / 1.15) && Math.hypot(...e4.at.map((x, i) => x - e3.at[i])) > 0.1 * 0.3, `the arrows turn the model by 10°, + comes closer, shift moves it (azimuth ${e0.az.toFixed(0)}° → ${e1.az.toFixed(0)}°, height ${e1.up.toFixed(0)}° → ${e2.up.toFixed(0)}°)`);
  await press('Home'); const e5 = eye(await cam()); check(near(e5.az, e0.az) && near(e5.r, e0.r), 'Home fits it again');
  const lath = () => kb.evaluate(() => ({ of: window.__mite.selected && window.__mite.selected.family + window.__mite.selected.index, said: document.getElementById('said').textContent }));
  await press('n'); const l0 = await lath(); await press('n'); const l1 = await lath(); await press('p', 'p'); const l2 = await lath(); await press('Escape'); const l3 = await lath();
  check(l0.of === 'A0' && l1.of === 'A1' && /^B\d+$/.test(l2.of) && l3.of === null && /family A #1 · length \d+\.\d\d m/.test(l1.said), `n and p step through the laths and say which (${l0.of}, ${l1.of}, back to ${l2.of}; "${l1.said}")`);
  await kb.click('#frame'); await idle();
  const says = await kb.evaluate(() => [document.getElementById('gl').getAttribute('aria-label'), document.getElementById('model-says').textContent]);
  check(/^3D model: .*laths of .*structure .*peak \d/.test(says[0]) && says[0].endsWith(says[1]), `the model says what it shows ("${says[1]}")`);
  await kb.close();
  }

  // 19. the viewer draws only when the picture changes, and never leaves an old one; the laths ride along while a shape is dragged and are traced once on release
  {
  const dg = await browser.newPage({ viewport: { width: 1280, height: 800 } });
  dg.on('pageerror', (e) => errors.push(e.message));
  const idle = () => dg.waitForFunction(() => { const s = window.__mite; return s?.netData && !s.loading && s.busy <= 0; }, null, { timeout: 300000 });
  const rest = () => dg.waitForFunction(() => !window.__mite.viewer.stale, null, { timeout: 60000 });
  await dg.goto(`${base}/index.html?v=${Date.now()}#spacing=8`); await idle(); await rest();
  const frames = () => dg.evaluate(() => window.__mite.viewer.renderer.info.render.frame);
  const f0 = await frames(); await dg.waitForTimeout(700); const f1 = await frames();
  check(f1 === f0, `nothing is drawn while nothing changes (${f1 - f0} frames in 0.7 s)`);

  // the canvas at rest against the same scene drawn again: equal, whatever was changed last
  const old = async () => { await idle(); await rest(); return dg.evaluate(() => { const v = window.__mite.viewer, a = v.canvas.toDataURL(); v.render(); return a === v.canvas.toDataURL() ? '' : 'old'; }); };
  const pic = () => dg.evaluate(() => window.__mite.viewer.canvas.toDataURL());
  const slide = (id, v) => dg.evaluate(([i, x]) => { const e = document.getElementById(i); e.value = x; e.dispatchEvent(new Event('input', { bubbles: true })); e.dispatchEvent(new Event('change', { bubbles: true })); }, [id, v]);
  const changes = {
    'dark page': () => dg.click('#theme'), wireframe: () => dg.click('#wire'), 'Gaussian K': () => dg.click('#modes [data-mode=K]'), 'surface opacity': () => slide('opacity', 0.9), zebra: () => dg.click('#modes [data-mode=zebra]'),
    'principal directions': () => dg.click('#dirs'), 'family A off': () => dg.click('#famA'), 'selected lath': () => dg.evaluate(() => { const v = window.__mite.viewer; v.onPickCurve(v.curveObjects.find((o) => o.family === 'B')); }),
    'top view': () => dg.click('.cam [data-view=top]'), 'crossing dots': () => dg.click('#crossings'), 'lath colours': () => dg.click('#colorutil'), 'another net': () => dg.click('#nets [data-net=conjugate]'),
    'window size': () => dg.setViewportSize({ width: 1100, height: 760 }),
  };
  const wrong = []; let last = await pic();
  for (const [what, change] of Object.entries(changes)) {
    await change();
    await dg.waitForFunction((p) => window.__mite.viewer.canvas.toDataURL() !== p, last, { timeout: 60000 }).catch(() => wrong.push(`${what}: not drawn`));
    if (await old()) wrong.push(`${what}: an old picture stays`);
    last = await pic();
  }
  check(wrong.length === 0, `every change reaches the screen (${wrong.join(', ') || Object.keys(changes).length + ' kinds'})`);

  // a drag: input events, and the release (change) only at the end
  const drag = (steps) => dg.evaluate(async (n) => {
    const S = window.__mite, i = document.querySelectorAll('#shape-params input')[1];
    for (let k = 0; k < n; k++) { const m = S.viewer.mesh; i.value = +i.value + 2 * i.step; i.dispatchEvent(new Event('input', { bubbles: true })); while (S.viewer.mesh === m || S.loading) await new Promise((r) => setTimeout(r, 2)); }
    const { surfaceFinder, placeOn } = await import(new URL('js/carry.js', document.baseURI)), v = S.viewer, find = surfaceFinder(S.vertices, S.triangles);
    let off = 0;
    for (const o of v.curveObjects) { const at = find(o.points), on = at && placeOn(at, S.vertices); o.points.forEach((p, j) => { off = Math.max(off, on ? Math.hypot(...p.map((x, a) => x - on[j][a])) : Infinity); }); }
    return { carried: v.carried, curves: v.curveObjects.filter((o) => o.line.visible).length, off: off / S.size, net: !!S.netData, hud: document.getElementById('hud-net').textContent, obj: document.getElementById('dl-curves').disabled };
  }, steps);
  await dg.goto('about:blank'); await dg.goto(`${base}/index.html?v=${Date.now()}`); await idle();
  const laths = await dg.evaluate(() => window.__mite.viewer.curveObjects.length);
  await dg.evaluate(() => { const k = window.__mite.kernel, call = k.call; window.__traces = 0; k.call = function (m, ...a) { if (m === 'net') window.__traces++; return call.call(this, m, ...a); }; });
  const d = await drag(3);
  check(d.carried && d.curves === laths && d.off < 1e-3 && !d.net && /ride along/.test(d.hud), `while a shape slider is dragged the laths stay on the surface (${d.curves} of ${laths}, at most ${d.off.toExponential(1)} of its size off it; "${d.hud}")`);
  await dg.evaluate(() => { window.__traces = 0; document.querySelectorAll('#shape-params input')[1].dispatchEvent(new Event('change', { bubbles: true })); });
  await idle(); await dg.waitForTimeout(700); await idle();
  const done = await dg.evaluate(() => ({ n: window.__traces, carried: window.__mite.viewer.carried, faded: window.__mite.viewer.curveObjects.some((o) => o.line.material.opacity < 1) }));
  check(done.n === 1 && !done.carried && !done.faded, `on release the net is traced, once (${done.n})`);
  const swap = await dg.evaluate(async () => {
    const S = window.__mite, m = S.viewer.mesh; document.querySelector('#shape-list [data-shape=monkey]').click();
    while (S.viewer.mesh === m) await new Promise((r) => setTimeout(r, 1));
    return { carried: S.viewer.carried, shape: S.shape };
  });
  check(swap.shape === 'monkey' && !swap.carried, 'another shape does not inherit the laths of the last one'); await idle();
  await dg.evaluate(() => document.querySelector('#shape-list [data-shape=catenoid]').click()); await dg.waitForFunction(() => window.__mite.surface === 'catenoid'); await idle();
  const c = await drag(2); await idle();
  check(c.carried && c.off < 0.01, `also where the quads flip their diagonals (catenoid, ${c.off.toExponential(1)})`);
  await dg.evaluate(() => document.querySelector('#shape-list [data-shape=loft]').click()); await dg.waitForFunction(() => window.__mite.surface === 'loft'); await idle();
  const loft = await dg.evaluate(async () => {
    const S = window.__mite, p = S.loft.flatControls()[5], m = S.viewer.mesh; S.viewer.onHandleDrag(5, [p[0], p[1], p[2] + 0.1 * S.size]);
    while (S.viewer.mesh === m || S.loading) await new Promise((r) => setTimeout(r, 2));
    return { carried: S.viewer.carried, n: S.viewer.curveObjects.length };
  });
  await idle(); check(loft.carried && loft.n > 0 && !(await old()), `and under a loft point being pulled (${loft.n} laths)`);
  await slide('spacing', 8); await dg.waitForFunction(() => window.__mite.busy <= 0 && !window.__mite.loading); await idle();
  const coarse = await dg.evaluate(() => ({ n: window.__mite.netData.countA + window.__mite.netData.countB, warn: document.getElementById('net-warn').textContent, stats: document.getElementById('net-stats').textContent }));
  check(coarse.n > 0 && !/NaN|Special|undefined/.test(coarse.warn + coarse.stats), `a web too coarse to have diagonals is drawn all the same (${coarse.n} laths, ${(/diagonals:[^—]*/.exec(coarse.stats) || ['no figures'])[0].trim()})`);
  await dg.close();
  }

  // 20. the motion is watched: it plays once when it is run, smoothly between the solved states and through them, with its player on the model; it rests on solved states only
  {
  const mo = await browser.newPage({ viewport: { width: 1024, height: 768 } });
  mo.on('pageerror', (e) => errors.push(e.message));
  const idle = () => mo.waitForFunction(() => { const s = window.__mite; return s?.netData && !s.loading && s.busy <= 0; }, null, { timeout: 300000 });
  const still = () => mo.waitForFunction(() => window.__mite.kin && !window.__mite.kinTimer, null, { timeout: 60000 });
  await mo.goto(`${base}/index.html?v=${Date.now()}#spacing=8`); await idle();
  const maths = await mo.evaluate(async () => {
    const { between, ease, easeBack } = await import(new URL('js/motion.js', document.baseURI));
    const state = (t) => ({ a: [[[Math.cos(t), Math.sin(t), t], [t, 0, 0]]], b: [], lathUtil: [t], fold: t / 4 }), s = [0, 1, 2, 3, 4].map((k) => state(k / 2));
    const off = (t) => { const p = between(s, t).a[0][0], q = state(t / 2).a[0][0]; return Math.hypot(...p.map((x, i) => x - q[i])); };
    return { at: Math.max(...[0, 1, 2, 3, 4].map(off)), mid: Math.max(off(1.5), off(2.3)), util: between(s, 1.5).util[0], ease: Math.max(...[0, 0.1, 0.5, 0.8, 1].map((p) => Math.abs(easeBack(ease(p)) - p))) };
  });
  check(maths.at < 1e-12 && maths.mid < 0.01 && Math.abs(maths.util - 0.75) < 1e-12 && maths.ease < 1e-7, `the motion between the states passes through each of them (${maths.at.toExponential(0)}) and follows a circle to ${maths.mid.toFixed(4)} of its radius`);

  // every frame of the first run, as it is drawn
  await mo.evaluate(() => {
    const S = window.__mite, v = S.viewer, move = v.moveCurves; window.__seen = [];
    v.moveCurves = function (a, b) { window.__seen.push(S.kinAt); return move.call(this, a, b); };
  });
  await mo.click('#kinrun'); await mo.waitForFunction(() => window.__mite.kinTimer, null, { timeout: 300000 });
  const on = await mo.evaluate(() => ({ player: !document.getElementById('player').classList.contains('hidden'), label: document.getElementById('pplay').getAttribute('aria-label') }));
  await still(); await idle();
  const seen = await mo.evaluate(() => { const s = window.__seen, S = window.__mite; return { n: s.length, between: s.filter((t) => Math.abs(t - Math.round(t)) > 0.01).length, forward: s.every((t, i) => !i || t >= s[i - 1]), first: s[0], end: S.kinAt, last: S.kin.states.length - 1, shown: S.kinShown, label: document.getElementById('pplay').getAttribute('aria-label') }; });
  check(on.player && /Pause/.test(on.label) && seen.n > 5 && seen.between > 0.5 * seen.n && seen.forward && seen.first < 1 && seen.end === seen.last && seen.shown === seen.last && /Play/.test(seen.label), `run once, it plays from the design to its end and stops there (${seen.n} frames, ${seen.between} between the states)`);
  // at rest: the solved state itself, whole in the picture
  const rest = () => mo.evaluate(() => {
    const S = window.__mite, st = S.kin.states[S.kinShown]; let off = 0;
    for (const o of S.viewer.curveObjects) { const c = (o.family === 'A' ? st.a : st.b)[o.index]; o.points.forEach((p, j) => { off = Math.max(off, Math.hypot(...p.map((x, i) => x - c[j][i]))); }); }
    return { off, at: S.kinAt, shown: S.kinShown, out: document.getElementById('pfold-out').textContent, panel: +document.getElementById('kfold').value, legend: document.getElementById('ulegend-title').textContent, fold: st.fold.toFixed(2) };
  });
  const inside = await mo.evaluate(() => { const v = window.__mite.viewer; v.camera.updateMatrixWorld(); let m = 0; for (const s of window.__mite.kin.states) for (const c of [...s.a, ...s.b]) for (const p of c) { const q = v.center.clone().set(...p).project(v.camera); m = Math.max(m, Math.abs(q.x), Math.abs(q.y)); } return m; });
  check(inside < 0.95, `the view takes in the whole motion (${(100 * inside).toFixed(0)} % of the way to the edge)`);
  const drag = (v, type) => mo.$eval('#pfold', (e, [x, t]) => { e.value = x; e.dispatchEvent(new Event(t, { bubbles: true })); }, [v, type]);
  await drag(2.4, 'input'); const p0 = await rest(); await drag(2.4, 'change'); const p1 = await rest();
  check(p0.at === 2.4 && p0.off > 0 && p0.shown === 2 && p1.at === 2 && p1.off === 0 && p1.panel === 2 && p1.out === `fold ${p1.fold}` && p1.legend.includes(`fold ${p1.fold}`), `the fold follows the finger between the states and rests on the nearest (${p1.out})`);
  await mo.focus('#pfold'); await mo.keyboard.press('ArrowRight'); const k1 = await rest(); await mo.keyboard.press('Home'); const k2 = await rest(); await mo.keyboard.press('End'); const k3 = await rest();
  check(k1.at === 3 && k2.at === 0 && k3.at === seen.last && k3.off === 0, 'the arrow keys go from state to state');
  await mo.click('#pplay'); await mo.waitForFunction(() => window.__mite.kinAt < 6, null, { timeout: 60000 }); await mo.click('#pplay'); const h = await rest();
  check(h.at === h.shown && h.off === 0 && h.at < 7 && !(await mo.evaluate(() => window.__mite.kinTimer)), `played back from the end and paused, it rests on a solved state (${h.out})`);
  await mo.click('#pplay'); await mo.click('#shown [data-show=net]');
  check(await mo.evaluate(() => !window.__mite.kinTimer && document.getElementById('player').classList.contains('hidden')), 'the net brought back stops the motion and takes its player away');
  // a system that asks for less movement
  await mo.emulateMedia({ reducedMotion: 'reduce' }); await mo.evaluate(() => { window.__seen = []; }); await mo.click('#kinrun'); await idle(); const q = await rest();
  check(q.at === seen.last && (await mo.evaluate(() => window.__seen.length)) === 0, 'with reduced motion asked for, the end is shown at once');
  await mo.close();
  }

  // 21. the key and the help on the model: colours, counts and plain words that follow the net, families switched there, the key gone when the laths wear other colours
  {
  const kc = await browser.newContext({ viewport: { width: 1024, height: 768 }, reducedMotion: 'reduce' });
  const ky = await kc.newPage(); ky.on('pageerror', (e) => errors.push(e.message));
  const idle = () => ky.waitForFunction(() => { const s = window.__mite; return s?.netData && !s.loading && s.busy <= 0; }, null, { timeout: 300000 });
  await ky.goto(`${base}/index.html?v=${Date.now()}#spacing=8`); await idle();
  const key = () => ky.evaluate(() => {
    const S = window.__mite, shown = (e) => !!e && e.getClientRects().length > 0, rgb = (q) => getComputedStyle(document.querySelector(q)).backgroundColor;
    const line = (f) => { const o = S.viewer.curveObjects.find((c) => c.family === f); if (!o) return null; const h = o.line.material.color.getHexString(); return `rgb(${[0, 2, 4].map((i) => parseInt(h.slice(i, i + 2), 16)).join(', ')})`; };
    const fams = [...document.querySelectorAll('#key-fams button')].map((b) => ({ id: b.dataset.fam, n: +b.querySelector('span').textContent, on: b.getAttribute('aria-pressed') === 'true', name: b.getAttribute('aria-label'), colour: rgb(`#key-fams [data-fam=${b.dataset.fam}] .sw`) === line(b.dataset.fam),
      drawn: S.viewer.curveObjects.filter((c) => c.family === b.dataset.fam).length, seen: S.viewer.curveObjects.filter((c) => c.family === b.dataset.fam && c.line.visible).length }));
    return { shown: shown(document.getElementById('key')), fams, words: document.getElementById('key-what').textContent, box: ['famA', 'famB', 'famG'].map((i) => document.getElementById(i).checked) };
  });
  const k0 = await key();
  check(k0.shown && k0.fams.map((f) => f.id).join('') === 'AB' && k0.fams.every((f) => f.n === f.drawn && f.n > 0 && f.colour && f.on && f.name === `family ${f.id}, ${f.n} laths`) && /upright/.test(k0.words), `the key names both families in the colours and numbers of the model (${k0.fams.map((f) => f.name).join('; ')})`);
  await ky.focus('#key-fams [data-fam=B]'); await ky.keyboard.press('Enter'); const k1 = await key(), held = await ky.evaluate(() => document.activeElement?.dataset?.fam);
  await ky.click('#undo'); await idle(); const k2 = await key();
  check(!k1.fams[1].on && k1.fams[1].seen === 0 && k1.fams[0].seen > 0 && !k1.box[1] && held === 'B' && k2.fams[1].on && k2.fams[1].seen === k2.fams[1].n && k2.box[1], 'a family is hidden from the key, the panel and undo follow, and the button keeps the focus');
  await ky.uncheck('#famA'); const k3 = await key(); await ky.check('#famA');
  check(!k3.fams[0].on, 'the key follows the switch in the panel');
  await ky.check('#diagonals'); await idle(); const k4 = await key();
  check(k4.fams.length === 3 && k4.fams[2].id === 'G' && k4.fams[2].colour && k4.fams[2].n === k4.fams[2].drawn && /third family/.test(k4.words), `the diagonals join the key (${k4.fams[2]?.name})`);
  await ky.uncheck('#diagonals'); await idle();
  // other colours on the laths: no key to the wrong colours
  await ky.check('#colorutil'); await idle(); const u1 = await key(); await ky.uncheck('#colorutil'); await idle(); const u2 = await key();
  await ky.click('#kinrun'); await idle(); const m1 = await key(); await ky.click('#kcolour [data-kc=off]'); const m2 = await key(); await ky.click('#shown [data-show=net]'); const m3 = await key();
  check(!u1.shown && u2.shown && !m1.shown && m2.shown && m2.fams.every((f) => f.colour) && m3.shown, 'the key goes while the laths are coloured by strain, and comes back with the family colours');
  // every net has its words; a net of one family has one entry
  const words = {};
  for (const n of ['conjugate', 'geodesic', 'geodesicBoth', 'streamMax', 'streamMin', 'chebyshev', 'isocurves']) { await ky.click(`#nets [data-net=${n}]`); await idle(); words[n] = await key(); }
  check(Object.values(words).every((k) => k.shown && k.words.length > 30 && !/undefined/.test(k.words) && k.fams.every((f) => f.n === f.drawn && f.colour)) && words.geodesic.fams.length === 1 && words.chebyshev.fams.length === 2, `each net says what its curves are (${Object.entries(words).map(([n, k]) => `${n} ${k.fams.length}`).join(', ')})`);
  await ky.click('#nets [data-net=none]'); await ky.waitForFunction(() => !window.__mite.netData, null, { timeout: 60000 });
  check(!(await key()).shown, 'without a net there is no key');
  // the help: opened by its button, lists what this net has, closed by Escape with the focus back
  await ky.click('#nets [data-net=asymptotic]'); await idle();
  const help = () => ky.evaluate(() => { const seen = (e) => e.getClientRects().length > 0; return { open: seen(document.getElementById('help')), rows: [...document.querySelectorAll('#help dt')].filter(seen).map((e) => e.textContent), exp: document.getElementById('help-open').getAttribute('aria-expanded'), focus: document.activeElement.id, hint: seen(document.querySelector('.hint.mouse')) }; });
  const h0 = await help(); await ky.click('#help-open'); const h1 = await help();
  await ky.focus('#help-close'); await ky.keyboard.press('Escape'); const h2 = await help();
  await ky.click('#nets [data-net=geodesic]'); await idle(); await ky.click('#help-open'); const h3 = await help(); await ky.click('#help-close');
  check(!h0.open && h0.hint && h1.open && h1.exp === 'true' && !h1.hint && h1.rows.includes('green point') && !h1.rows.includes('drag the green knob') && !h2.open && h2.exp === 'false' && h2.focus === 'help-open' && h3.rows.includes('drag the green knob') && !h3.rows.includes('green point'), `the help lists what can be done with this net (${h1.rows.join(', ')})`);
  await ky.mouse.move(300, 300); await ky.mouse.down(); await ky.mouse.move(340, 310, { steps: 3 }); await ky.mouse.up();
  check(!(await help()).hint, 'once the model was turned, the line on turning it is gone');
  await kc.close();
  // phone: everything on the model fits, apart and inside it, with the help open too
  const kp = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
  const kq = await kp.newPage(); kq.on('pageerror', (e) => errors.push(e.message));
  await kq.goto(`${base}/index.html?v=${Date.now()}#spacing=8&diagonals=1`); await kq.waitForFunction(() => { const s = window.__mite; return s?.netData && !s.loading && s.busy <= 0; }, null, { timeout: 300000 });
  await kq.tap('#help-open');
  const fit = await kq.evaluate(() => {
    const st = document.getElementById('stage').getBoundingClientRect(), r = ['#help', '#key', '.cam', '.steps'].map((q) => document.querySelector(q).getBoundingClientRect());
    const hit = (a, b) => a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;
    return { apart: r.every((a, i) => r.every((b, j) => i >= j || !hit(a, b))), inside: r.every((a) => a.width > 0 && a.left >= 0 && a.right <= innerWidth && a.top >= st.top && a.bottom <= st.bottom), fams: document.querySelectorAll('#key-fams button').length, tall: Math.min(...[...document.querySelectorAll('#key-fams button')].map((b) => b.offsetHeight)), touch: [...document.querySelectorAll('#help dt')].filter((e) => e.getClientRects().length).map((e) => e.textContent) };
  });
  check(fit.apart && fit.inside && fit.fams === 3 && fit.tall >= 28 && fit.touch.includes('press and hold') && !fit.touch.includes('scroll'), `phone: key, help and view buttons fit side by side on the model (${JSON.stringify(fit)})`);
  await kp.close();
  }

  // 22. the result on the model follows the net: spacing, shape and undo keep the structure or the motion on screen, solved for the new laths; the others wait on their switch; a slow one waits to be asked
  {
  const fw = await browser.newPage({ viewport: { width: 1280, height: 800 }, reducedMotion: 'reduce' });
  fw.on('pageerror', (e) => errors.push(e.message));
  const idle = () => fw.waitForFunction(() => { const s = window.__mite; return s?.netData && !s.loading && s.busy <= 0; }, null, { timeout: 300000 });
  const set = async (id, v) => { await fw.$eval(id, (e, x) => { e.value = x; e.dispatchEvent(new Event('input', { bubbles: true })); e.dispatchEvent(new Event('change', { bubbles: true })); }, v); await idle(); };
  const live = (ms) => fw.evaluate((x) => { window.__mite.liveMs = x; }, ms);
  const read = () => fw.evaluate(() => {
    const s = window.__mite, t = (id) => document.getElementById(id).textContent, sw = [...document.querySelectorAll('#shown button:not(.hidden)')];
    const net = s.netData.countA + s.netData.countB, drawn = s.viewer.curveObjects.length;
    return { show: s.show, net, drawn, util: s.frame?.maxUtilization, laths: s.frame?.lathUtilization.length, moving: s.kin?.states[0].a.length + s.kin?.states[0].b.length, fold: s.kin?.states[s.kinShown].fold, timer: !!s.kinTimer,
      switch: document.getElementById('shown').classList.contains('hidden') ? '' : sw.map((b) => b.dataset.show + (b.classList.contains('old') ? '*' : '')).join(), legend: t('ulegend-title'), note: t('structure-old'), said: t('said'), frame: t('frame-stats') };
  });
  await fw.goto(`${base}/index.html?v=${Date.now()}#spacing=8&thick=40`); await idle(); await live(1e9);
  await fw.click('#piecesrun'); await idle(); await fw.click('#frame'); await idle(); const a0 = await read();
  await set('#spacing', 10); const a1 = await read();
  check(a0.show === 'structure' && a1.show === 'structure' && a1.net < a0.net && a1.laths === a1.net && a1.drawn === a1.net && a1.util !== a0.util && a1.legend.includes(a1.util.toFixed(2)) && a1.switch === 'net,pieces*,structure', `another spacing, and the structure stays on the model, solved for the new laths (${a0.net} → ${a1.net} laths, utilization ${a0.util.toFixed(2)} → ${a1.util.toFixed(2)}; ${a1.switch})`);
  await fw.click('#shown [data-show=pieces]'); await idle(); const a2 = await read();
  check(a2.show === 'pieces' && a2.switch === 'net,pieces,structure' && (await fw.evaluate(() => window.__mite.pieces.laths)) === a2.net, 'a result that waits is solved when its switch is pressed');
  await fw.click('#shown [data-show=structure]'); await fw.click('#undo'); await idle(); const a3 = await read();
  check(a3.show === 'structure' && a3.net === a0.net && Math.abs(a3.util - a0.util) < 1e-6 * a0.util, `undo brings the net back with its structure (utilization ${a3.util.toFixed(2)})`);
  // the shape itself, dragged: the laths ride along, then the structure of the new shape
  await fw.$eval('#shape-params input', (e) => { for (const v of [2.2, 2.4]) { e.value = v; e.dispatchEvent(new Event('input', { bubbles: true })); } e.dispatchEvent(new Event('change', { bubbles: true })); });
  await fw.waitForFunction(() => { const s = window.__mite; return s.netData && !s.loading && s.busy <= 0 && s.show === 'structure'; }, null, { timeout: 120000 }).catch(() => {}); const a4 = await read();
  check(a4.show === 'structure' && a4.util !== a3.util && a4.laths === a4.net, `another size of the shape keeps the structure too (${a4.util?.toFixed(2)})`);
  // changes faster than the solves: the last net wins, with its own structure
  await fw.evaluate(async () => {
    const at = (q, v) => { const e = document.querySelector(q); e.value = v; for (const t of ['input', 'change']) e.dispatchEvent(new Event(t, { bubbles: true })); };
    for (let k = 0; k < 20; k++) { at(k % 2 ? '#spacing' : '#shape-params input', k % 2 ? 6 + ((5 * k) % 9) / 2 : 1.8 + (k % 7) / 10); await new Promise((r) => setTimeout(r, (74 * k) % 420)); }
  });
  await fw.waitForFunction(() => { const s = window.__mite; return s.netData && !s.loading && s.busy <= 0 && s.show === 'structure'; }, null, { timeout: 120000 }).catch(() => {}); const a7 = await read();
  check(a7.show === 'structure' && a7.laths === a7.net && a7.drawn === a7.net, `twenty changes in a row end on the last net with its structure (${a7.laths} of ${a7.net} laths)`);
  // looking at the net is a choice: nothing jumps in front of it
  await fw.click('#shown [data-show=net]'); await set('#spacing', 9); const a5 = await read();
  check(a5.show === 'net' && a5.switch === 'net,pieces*,structure*' && /net changed/.test(a5.note) && a5.frame === '', `with the net on the model the net stays, and the panel says what is out of date ("${a5.note}")`);
  await fw.click('#shown [data-show=structure]'); await idle(); await fw.click('#crossings'); await set('#spacing', 8.5); const a6 = await read();
  check(a6.show === 'net', 'a net setting that traces nothing leaves the net on the model for the next one');
  // the motion keeps its fold and does not play again
  await fw.click('#kinrun'); await idle(); await set('#kfold', 4); const m0 = await read(); await set('#spacing', 10); const m1 = await read();
  check(m1.show === 'motion' && m1.moving === m1.net && m1.net !== m0.net && Math.abs(m1.fold - m0.fold) < 1e-9 && !m1.timer, `the motion follows at the fold it stood at (${m1.fold})`);
  // slow: not by itself; finer nets count as slower than the last one
  await fw.click('#frame'); await idle();
  const quick = await fw.evaluate(() => { const s = window.__mite; s.liveMs = 2 * s.took.structure.ms; return s.took.structure.laths; });
  await set('#spacing', 5); const s1 = await read();
  check(s1.net > 1.5 * quick && s1.show === 'net' && s1.switch.includes('structure*'), `a much finer net is not solved by itself on a slow machine (${quick} → ${s1.net} laths; ${s1.switch})`);
  await live(1e9); await set('#spacing', 10); const s2 = await read();
  check(s2.show === 'structure' && s2.laths === s2.net, 'and is again once it is quick');
  // a net that cannot carry the result says so; another shape or an example starts afresh
  await fw.click('#shown [data-show=motion]'); await idle(); await fw.click('#nets [data-net=conjugate]'); await idle(); const n1 = await read();
  check(n1.show === 'net' && !n1.switch.includes('motion') && n1.switch.includes('structure*'), `curvature lines do not move: the motion leaves the switch (${n1.switch})`);
  await fw.click('#examples button:nth-child(2)'); await idle(); const n2 = await read();
  check(n2.show === 'net' && n2.switch === '' && n2.note === '', 'an example starts from its net');
  await fw.click('#frame'); await idle(); await fw.evaluate(() => window.__miteSelectShape('enneper3')); await idle(); const n3 = await read();
  check(n3.show === 'net' && n3.switch === '', 'so does another shape');
  await fw.close();
  }

  // 23. joints on the patterns: every crossing is marked on both laths, with the other's name, where it is on the 3D curve and, on flat laths, at its angle and on the right side
  {
  const jp = await browser.newPage({ viewport: { width: 1280, height: 800 }, acceptDownloads: true, reducedMotion: 'reduce' });
  jp.on('pageerror', (e) => errors.push(e.message));
  const idle = () => jp.waitForFunction(() => { const s = window.__mite; return s?.netData && !s.loading && s.busy <= 0; }, null, { timeout: 300000 });
  const get = async () => { const w = jp.waitForEvent('download', { timeout: 120000 }); await jp.click('#dl-pattern'); return require('fs').readFileSync(await (await w).path(), 'utf8'); };
  // the file read back: its laths with their axis and marks, measured against the 3D curves
  const measure = (svg) => jp.evaluate((text) => {
    const S = window.__mite, doc = new DOMParser().parseFromString(text, 'image/svg+xml'), mm = 1000 * +document.getElementById('span').value / Math.max(...[0, 1, 2].map((k) => S.stats.max[k] - S.stats.min[k]));
    const g = document.getElementById('diagonals').checked ? S.netData.g : [], fam = { A: S.netData.a, B: S.netData.b, G: g }, V = S.vertices, N = S.curv.normals;
    const sub = (a, b) => a.map((x, i) => x - b[i]), dot = (a, b) => a.reduce((t, x, i) => t + x * b[i], 0), cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]], unit = (a) => a.map((x) => x / Math.hypot(...a));
    const turned = (line, s, d) => { let at = 0; for (let i = 0; i + 2 < line.length; i++) { const u = sub(line[i + 1], line[i]), L = Math.hypot(...u); at += L; if (Math.abs(at - s) < 1e-3 * L) return unit(unit(u).map((x, k) => x + unit(sub(line[i + 2], line[i + 1]))[k])); } return d; }; // at a station, between its two segments
    const along = (line, p) => { let best = { d: Infinity }, s = 0; for (let i = 0; i + 1 < line.length; i++) { const u = sub(line[i + 1], line[i]), L = Math.hypot(...u), t = Math.min(1, Math.max(0, dot(sub(p, line[i]), u) / (L * L))), d = Math.hypot(...sub(p, line[i].map((x, k) => x + t * u[k]))); if (d < best.d) best = { d, s: s + t * L, dir: unit(u) }; s += L; } return { ...best, dir: turned(line, best.s, best.dir) }; };
    const point = (line, s, whole = s) => { for (let i = 0; i + 1 < line.length; i++) { const u = sub(line[i + 1], line[i]), L = Math.hypot(...u); if (s <= L || i + 2 === line.length) return { p: line[i].map((x, k) => x + s / L * u[k]), dir: turned(line, whole, unit(u)) }; s -= L; } };
    const out = { laths: 0, marks: 0, pairs: new Set(), off: 0, angle: 0, side: 0, outside: 0, past: 0, over: 0 };
    for (const el of doc.querySelectorAll('g')) {
      out.laths++; const line = fam[el.id[0]][+el.id.slice(1)], pts = (e) => e.getAttribute('points').split(' ').map((q) => q.split(',').map(Number));
      const axis = pts(el.querySelector('polyline:not(.joint)')), flat = el.querySelector('text').textContent.includes('outer face'), rows = {};
      for (const t of el.querySelectorAll('text.joint')) {
        const l = []; for (let e = t.previousElementSibling; e?.matches('polyline.joint'); e = e.previousElementSibling) l.unshift(pts(e)); // its lines stand just before the name
        const at = t.getAttribute('transform').match(/translate\(([-\d.]+) ([-\d.]+)\)/).slice(1).map(Number), here = along(axis, at);
        const size = +t.getAttribute('font-size'), row = +t.getAttribute('y') < 0 ? 'up' : 'down', from = here.s + +t.getAttribute('x'); if (from < (rows[row] ?? -1)) out.over++; rows[row] = from + 0.55 * size * t.textContent.length;
        if (here.d > 0.1 || !l.length) out.outside++;
        if (l.some((q) => q.some((e) => along(axis, e).d > 0.52 * +document.getElementById('width').value))) out.past++;
        t.textContent.split(' + ').forEach((name, i) => {
          out.marks++; const key = [el.id, name].sort().join(), other = fam[name[0]][+name.slice(1)]; if (out.pairs.has(key)) out.pairs.delete(key); else out.pairs.add(key);
          const m = l[i] || l[0], n = [-here.dir[1], here.dir[0]], r = dot(sub(at, m[0]), n) / dot(sub(m[1], m[0]), n), x = point(line, along(axis, m[0].map((v, k) => v + r * (m[1][k] - v))).s / mm), y = along(other, x.p); out.off = Math.max(out.off, y.d * mm); // as far along the lath in 3D, the other one passes here
          if (!flat) return; // below 9° between the laths the line is drawn at 9°
          const d = unit(sub(m[1], m[0])), c = Math.abs(dot(d, here.dir)), want = Math.abs(dot(x.dir, y.dir)); out.angle = Math.max(out.angle, Math.abs(Math.acos(Math.min(1, c)) - Math.max(Math.acos(Math.min(1, want)), Math.asin(0.15))) * 180 / Math.PI);
          let near = 0, far = Infinity; for (let v = 0; v < V.length; v += 3) { const q = (V[v] - x.p[0]) ** 2 + (V[v + 1] - x.p[1]) ** 2 + (V[v + 2] - x.p[2]) ** 2; if (q < far) { far = q; near = v; } }
          const left = cross([N[near], N[near + 1], N[near + 2]], x.dir), turn = Math.sign(dot(y.dir, left) * dot(y.dir, x.dir)), drawn = -Math.sign((here.dir[0] * d[1] - here.dir[1] * d[0]) * dot(d, here.dir)); // the sheet's y runs down
          if (want > 0.05 && turn !== drawn) out.side++;
        });
      }
    }
    return { ...out, pairs: out.pairs.size, want: S.netData.crossings.count };
  }, svg);
  await jp.goto(`${base}/index.html?v=${Date.now()}#spacing=8`); await idle(); const j0 = await measure(await get());
  check(j0.marks === 2 * j0.want && j0.want > 20 && j0.pairs === 0 && j0.outside === 0 && j0.past === 0 && j0.over === 0 && j0.off < 3, `every crossing is marked on both its laths, with the other's name (${j0.want} joints, at most ${j0.off.toFixed(2)} mm off the 3D curve)`);
  await jp.goto('about:blank'); await jp.goto(`${base}/index.html?v=${Date.now()}#n=geodesicBoth&spacing=10&famangle=70&width=100`); await idle(); const j1 = await measure(await get());
  check(j1.marks === 2 * j1.want && j1.pairs === 0 && j1.outside === 0 && j1.off < 5 && j1.angle < 3 && j1.side === 0 && j1.past === 0 && j1.over === 0, `flat laths: the line lies as the other lath does, seen from outside (${j1.want} joints, ${j1.angle.toFixed(2)}°, ${j1.side} on the wrong side, ${j1.off.toFixed(2)} mm at most)`);
  await jp.goto('about:blank'); await jp.goto(`${base}/index.html?v=${Date.now()}#spacing=10&diagonals=1`); await idle(); const j2 = await measure(await get());
  check(j2.marks > 2 * j2.want && j2.pairs === 0 && j2.outside === 0 && j2.over === 0 && j2.off < 5 && j2.angle < 3 && j2.side === 0, `three families: the diagonals are marked too, beside the lath they share a joint with (${j2.marks} names, ${j2.angle.toFixed(2)}° and ${j2.off.toFixed(2)} mm at most)`);
  // one lath, in the panel and in its file
  await jp.evaluate(() => { const v = window.__mite.viewer; v.onPickCurve(v.curveObjects.find((o) => o.family === 'B' && o.index === 2)); }); await jp.waitForFunction(() => window.__mite.lath?.marks, null, { timeout: 60000 });
  const one = await jp.evaluate(() => window.__mite.lath.marks.flatMap((m) => m.others)), file = await get();
  check(one.length > 2 && one.every((n) => /^[AG]\d+$/.test(n)) && [...file.matchAll(/<text class="joint"[^>]*>([^<]+)</g)].flatMap((m) => m[1].split(' + ')).join() === one.join(), `the selected lath shows its joints in the panel, the same as in its file (${one.join(', ')})`);
  await jp.close();
  }

  // the header reads kempff/seleme + (mark) mite, on one line
  const head = await page.evaluate(() => { const e = [...document.querySelectorAll('.top > .brand, .top > .sep, .top > .mark, .top > .title')], b = e.map((x) => x.getBoundingClientRect()); return { says: e.map((x) => x.matches('img') ? '*' : x.textContent.trim()).join(' '), row: b.every((r, i) => r.height > 0 && r.height < 30 && (!i || r.left >= b[i - 1].right)) }; });
  check(head.says === 'kempff/seleme + * mite' && head.row, `the header reads "${head.says}"`);

  const broken = await page.$$eval('img', (imgs) => imgs.filter((i) => !i.complete || i.naturalWidth === 0).map((i) => i.getAttribute('src')));
  check(broken.length === 0, `all icons load (${broken.join(', ') || 'none broken'})`);
  check(errors.length === 0, `no page errors (${errors.join(' | ') || 'none'})`);

  await browser.close();
  console.log(`${fails.length === 0 ? 'OK' : fails.length + ' FAILED'}`);
  process.exit(fails.length ? 1 : 0);
})();
