// Mite interactive: wires the panel to the kernel (Mite.Core on WebAssembly,
// in a Web Worker) and the three.js viewer.

import { Kernel } from './kernel.js';
import { Viewer } from './viewer.js';
import { Color as THREE_COLOR } from 'three';
import { jointsByLath, marksOn } from './joints.js';
import { netWords, keyButtons } from './key.js';
import { diverging, sequential, utilizationColor, legendGradient, legendTicks, UTIL_STOPS } from './colormaps.js';
import { Loft } from './loft.js';
import { readMeshFile } from './loaders.js';
import { drawLathPlot, drawUnroll } from './plots.js';
import { SHAPES, GROUPS, CLASSES, symbolSVG } from './shapes.js';
import { meshToOBJ, curvesToOBJ, curvesToDXF, patternsToSVG, pictureWithLegend, save } from './export.js';
import { CONTROLS, EXAMPLES, encodeDesign, decodeDesign, setControl } from './design.js';
import { History } from './history.js';
import { radioGroups, listbox, modelKeys } from './a11y.js';
import { sameGrid, surfaceFinder } from './carry.js';
import { between, ease, easeBack } from './motion.js';

const $ = (id) => document.getElementById(id);

// ---------------------------------------------------------------------------
// Catalogue
// ---------------------------------------------------------------------------

const MODE_NOTES = {
  shaded: 'Plain shading.',
  K: 'Gaussian curvature K = k1·k2 (angle defect over mixed Voronoi areas). Blue K < 0: saddle-shaped, asymptotic curves exist. Red K > 0: dome-shaped.',
  H: 'Mean curvature H = (k1 + k2)/2 from the cotangent Laplacian. H = 0 is a minimal (soap-film) surface.',
  k1: 'Maximum principal curvature (Rusinkiewicz per-face fit, tensor-smoothed over the rings set below).',
  k2: 'Minimum principal curvature. On a developable surface it is 0.',
  radius: 'Smallest bending radius 1/max(|k1|,|k2|): compare with the radius your lath or panel can take.',
  zebra: 'Reflection lines. Kinked stripes mean a tangent break (G0), smooth stripes G2. View-dependent, computed in the shader.',
  anticlastic: 'Usable anticlastic region: K < 0 and the two asymptotic families crossing at more than 15°. Asymptotic nets fill only this region.',
};

const NET_NOTES = {
  none: '',
  asymptotic: 'Both families of asymptotic curves (zero normal curvature): laths bend only about their weak axis and twist — stand them upright. Symmetric web (Schling): nodes every spacing along the two asymptotic curves through the seed, every other node the crossing of the curves through them — an asymptotic parameterisation is fixed by exactly that, so the web is a clean quad net with no stubs and no T-junctions, and it keeps the surface\'s symmetry. On a minimal surface the laths cross at 90° (identical joints); on a surface of revolution the meridian diagonals are geodesics (an AAG web). Border / seed-cross webs and the evenly spaced fill are the older layouts.',
  conjugate: 'The two principal curvature line families: an approximate conjugate net, the layout for planar-quad panels. Undefined at umbilics.',
  geodesic: 'One family of straightest geodesics. Web: seeded every spacing along the border (or along the perpendicular geodesic through the seed), each run until it leaves the mesh — neighbours converge where K > 0 and diverge where K < 0 (Jacobi), so the strips are only even where the surface allows. Fill: grown sideways from the seed, each new geodesic starting at the angle that keeps its strip closest to constant width (Jacobi field), stopped where strips close. Flat laths follow geodesics without in-plane bending.',
  geodesicBoth: 'Two geodesic families crossing at the family angle at the seed, each grown with Jacobi start angles.',
  streamMax: 'Lines of maximum principal curvature, evenly spaced.',
  streamMin: 'Lines of minimum principal curvature, evenly spaced.',
  chebyshev: 'Compass-method Chebyshev net: every edge has the same length — the flat-lattice kinematics of an elastic gridshell. The angles collapse where the net locks.',
  isocurves: 'Level curves of a scalar field on the mesh (marching triangles).',
};

const END_CLASS = [
  { name: 'on the border', role: null, what: 'the curve reached the mesh border — no marker' },
  { name: 'at the K = 0 line', role: 'famA', what: 'the curve stopped where the asymptotic directions cease to exist (K ≥ 0 or the families cross below the minimum angle): there is no asymptotic curve beyond' },
  { name: 'on a neighbour (T-junction)', role: 'mark', what: 'the curve stopped on a neighbouring curve of its own family: the evenly spaced fill does this wherever the spacing closes; a web only where the family converges until two laths would touch' },
  { name: 'step limit', role: 'famB', what: 'the curve hit the step budget without reaching a border (closed or very long surface)' },
];
// End markers and the seed are palette roles (Mite.Core MitePalette through palette.js): the viewer
// resolves them per theme and app.css carries the same colours as --famA, --mark, --famB and --seed.

// ---------------------------------------------------------------------------
// State
// ---------------------------------------------------------------------------

const DEFAULT_DIR = [1, 0.35, 0];
const S = {
  kernel: null, viewer: null,
  shape: 'saddle', params: {}, res: 40,
  vertices: null, triangles: null, stats: null, size: 1, center: [0, 0, 0],
  curv: null, mode: 'shaded', smooth: 2,
  net: 'none', netData: null, seed: -1, seedPoint: null, seedNormal: [0, 0, 1], dir: DEFAULT_DIR.slice(),
  loft: null, file: null,
  lath: null, selected: null, lathUtil: null,
  frame: null, aag: null, kin: null, kit: null, panels: null, pieces: null, kinTimer: null, drive: 'flatten', picked: [], picking: false,
  busy: 0, gen: 0, loading: false, layout: 3,
  history: new History(), fitted: null, cameraHome: null, addressDue: false,
  surface: null, // what S.vertices is a mesh of: a shape's name or the visitor's file
  show: 'net', // what the model shows: the net or one of the results (showResult)
  kinShown: 0, kinAt: 0, // the state of the motion whose figures are shown, and where between the states the model is
  want: null, left: null, // results the last net had, to be solved again on the new one, and the one a net setting is about to replace (follow)
  era: 0, solved: {}, took: {}, liveMs: 1500, // the settings each result was solved with, how long that took, and what still counts as immediate (refresh)
};

function busy(on, text) {
  S.busy += on ? 1 : -1;
  $('busy').classList.toggle('hidden', S.busy <= 0);
  if (text) { S.busyText = text; $('busy-text').textContent = text; }
  if (S.busy <= 0) { updateExports(); describeModel(); }
}
// percent done of the running solve (the kernel's progress reports): "moving the mechanism… · pressing flat 42 %"
// — Nielsen's 10-second limit asks for a percent-done indicator and a way to interrupt (the stop button beside it)
function working(fraction, stage) {
  if (S.busy <= 0) return;
  const pct = Math.floor(100 * Math.max(0, Math.min(1, fraction)));
  $('busy-text').textContent = `${S.busyText || 'computing…'} · ${stage ? stage + ' ' : ''}${pct} %`;
}
async function withBusy(text, fn) {
  busy(true, text);
  try { return await fn(); } finally { busy(false); }
}
const fmt = (x, d = 3) => Number.isFinite(x) ? (+x).toFixed(d) : '–';
const pct = (v) => (v / 100) * S.size;
// metres per model unit: the real span (Shape block) over the larger horizontal extent
function toMetres() { if (!S.stats) return 1; const dx = S.stats.max[0] - S.stats.min[0], dy = S.stats.max[1] - S.stats.min[1]; return (+$('span').value) / Math.max(1e-9, dx, dy); }
const mmToModel = (mm) => mm / 1000 / toMetres();
const K = (method, ...args) => S.kernel.call(method, ...args);

// ---------------------------------------------------------------------------
// Shape
// ---------------------------------------------------------------------------

function shapeCard(key, big = false) {
  const sh = SHAPES[key], c = CLASSES[sh.cls];
  return `<span class="sym${big ? ' big' : ''}">${symbolSVG(key, big ? 56 : 44)}</span>` +
    `<span class="txt"><span class="nm">${sh.name}<i class="cls ${c.dot}" title="${c.tag}"></i><em>${c.tag}</em></span>` +
    sh.formula.map((f) => `<span class="fx">${f}</span>`).join('') + '</span>';
}

function buildShapeUI() {
  const cur = $('shape-current'), list = $('shape-list');
  list.innerHTML = GROUPS.map((g) => `<div class="sgroup" role="group" aria-label="${g.title}"><h3 aria-hidden="true">${g.title}${g.sub ? `<small>${g.sub}</small>` : ''}</h3>` +
    g.keys.map((k) => `<button class="sitem" role="option" data-shape="${k}">${shapeCard(k)}</button>`).join('') + '</div>').join('');
  const open = listbox(cur, list);
  cur.addEventListener('click', () => open(list.classList.contains('hidden')));
  list.addEventListener('click', (e) => {
    const b = e.target.closest('[data-shape]'); if (!b) return;
    open(false);
    selectShape(b.dataset.shape);
  });
  document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && !list.classList.contains('hidden')) open(false); });
  $('res').addEventListener('input', (e) => { $('res').nextElementSibling.value = e.target.value; });
  $('res').addEventListener('change', (e) => { S.res = +e.target.value; loadShape(); });
  renderShapeParams();
}

function selectShape(key) {
  if (!SHAPES[key]) return;
  S.shape = key; S.seed = -1;
  renderShapeParams();
  loadShape();
}

function renderShapeParams() {
  const def = SHAPES[S.shape];
  const box = $('shape-params');
  box.innerHTML = '';
  S.params = {};
  def.params.forEach(([name, min, max, val, step], i) => {
    S.params[i] = val;
    const row = document.createElement('div');
    row.className = 'row slider';
    row.innerHTML = `<label for="param-${i}">${name}</label><input id="param-${i}" type="range" min="${min}" max="${max}" step="${step}" value="${val}"><output>${val}</output>`;
    const inp = row.querySelector('input');
    inp.addEventListener('input', () => { row.querySelector('output').value = inp.value; S.params[i] = +inp.value; loadShape({ light: true }); });
    inp.addEventListener('change', () => { S.params[i] = +inp.value; loadShape(); });
    box.appendChild(row);
  });
  $('shape-current').innerHTML = shapeCard(S.shape, true) + '<span class="chev" aria-hidden="true">▾</span>';
  document.querySelectorAll('#shape-list [data-shape]').forEach((b) => { const on = b.dataset.shape === S.shape; b.classList.toggle('on', on); b.setAttribute('aria-selected', on ? 'true' : 'false'); });
  $('file-row').classList.toggle('hidden', S.shape !== 'file');
  $('res').closest('.row').classList.toggle('hidden', S.shape === 'file');
  $('shape-note').textContent = def.note;
}

let lightPending = false, lightRunning = false;
async function loadShape({ light = false } = {}) {
  if (!S.kernel) return;
  if (light) { // slider or handle being dragged: coalesce, latest wins
    lightPending = true;
    if (lightRunning) return;
    lightRunning = true;
    try { while (lightPending) { lightPending = false; await applyShape(true); } } finally { lightRunning = false; }
    return;
  }
  await withBusy('building shape…', () => applyShape(false));
}

async function applyShape(light) {
  const gen = ++S.gen;
  clearTimeout(netTimer); // this load traces the net itself, or asks again when the drag pauses
  // While a shape is in flight, S.size / S.stats still describe the previous
  // mesh (or the placeholder size 1 at boot). traceNet() refuses to run in
  // that window: a trace issued then would queue behind the new mesh in the
  // worker and run with a spacing scaled to the wrong size — at boot 4 % of
  // 1 instead of 4 % of the mesh, i.e. hundreds of near-endless curves and
  // an app stuck on "tracing…". The load itself re-traces when it lands.
  S.loading = true;
  try { await applyShapeInner(gen, light); }
  finally { if (gen === S.gen) S.loading = false; } // a superseded load leaves the flag to its successor
}

async function applyShapeInner(gen, light) {
  let stats;
  if (S.shape === 'loft') {
    if (!S.loft) S.loft = new Loft(4, 6, 3);
    const g = S.loft.build(Math.max(12, S.res), Math.max(9, Math.round(S.res * 0.75)));
    stats = await K('loadMesh', g.vertices, g.triangles, false);
  } else if (S.shape === 'file') {
    if (!S.file) { $('mesh-stats').textContent = 'Choose or drop a file.'; return; }
    stats = await K('loadMesh', S.file.vertices, S.file.triangles, $('weld').checked);
  } else {
    const p = SHAPES[S.shape].params.map((_, i) => S.params[i] ?? 0);
    const res = S.shape === 'torus' || S.shape === 'hyperboloid' || S.shape === 'catenoid' ? Math.round(S.res * 1.5) : S.res;
    stats = await K('shape', S.shape, p[0] || 0, p[1] || 0, p[2] || 0, res);
  }
  if (gen !== S.gen) return; // superseded
  const vertices = await K('vertices'), triangles = await K('triangles');
  if (gen !== S.gen) return;
  // the laths ride along while the same surface changes under them; another surface, grid or result takes them off
  const surface = S.shape === 'file' ? S.file : S.shape, before = S.vertices && { vertices: S.vertices, triangles: S.triangles };
  const carry = !!before && S.net !== 'none' && (S.show === 'net' || S.show === 'structure') && S.surface === surface && S.viewer.curveObjects.length > 0 &&
    sameGrid(before.vertices.length, before.triangles, vertices.length, triangles);
  S.surface = surface; S.stats = stats; S.vertices = vertices; S.triangles = triangles;
  const d = [0, 1, 2].map((k) => stats.max[k] - stats.min[k]);
  S.size = Math.hypot(...d) || 1;
  S.center = [0, 1, 2].map((k) => 0.5 * (stats.max[k] + stats.min[k]));
  // a new surface is framed; the same one keeps the view the visitor turned to while its size or resolution changes
  const fit = !light && (S.fitted !== surface || (S.shape !== 'loft' && !viewMoved()));
  if (!light) S.fitted = surface;
  S.viewer.setMesh(S.vertices, S.triangles, { fit });
  if (S.shape === 'loft') S.viewer.setHandles(S.loft.flatControls(), 0.012 * S.size); else S.viewer.clearHandles();
  $('mesh-stats').innerHTML = `<b>${stats.vertices}</b> vertices · <b>${stats.faces}</b> triangles · avg edge <b>${fmt(stats.avgEdge)}</b> · border vertices <b>${stats.boundaryVertices}</b>` +
    (stats.welded ? ` · welded <b>${stats.welded}</b>` : '') + (stats.removedFaces ? ` · removed <b>${stats.removedFaces}</b> faces` : '') + ` · ${stats.ms} ms`;
  $('hud-shape').textContent = `${SHAPES[S.shape].name} · ${stats.vertices} v · size ${fmt(S.size, 2)}`;
  S.curv = null; S.lath = null; S.selected = null; S.netData = null; S.lathUtil = null; S.aag = null; S.picked = [];
  dropResults(); showPicked(); S.viewer.clearOverlay('sweepAll');
  if (carry) {
    S.viewer.carryCurves(() => surfaceFinder(before.vertices, before.triangles), vertices);
    $('hud-net').textContent = 'laths ride along · traced when you pause';
  } else S.viewer.clearCurves();
  for (const t of ['ends', 'seed', 'guide', 'panels', 'panelsEdges']) S.viewer.clearOverlay(t);
  clearNetDecor(); showUtilLegend(false);
  if (light) S.viewer.clearDirectionHandle();
  $('lath-result').classList.add('hidden');
  updateSpacingReadout();
  S.loading = false; // the mesh, size and stats are current from here on
  await applyMode();
  if (S.seed >= S.stats.vertices) S.seed = -1;
  if (!light) { await updateSeedHandle(); S.cameraHome = S.viewer.fittedCamera(); }
  if (!light && S.net !== 'none') await traceNet();
  if (light && S.net !== 'none') scheduleNet();
}

let netTimer = null;
function scheduleNet() { clearTimeout(netTimer); netTimer = setTimeout(() => traceNet(), 350); }

// ---------------------------------------------------------------------------
// Analysis colouring
// ---------------------------------------------------------------------------

async function ensureCurvature() {
  if (!S.curv) {
    const gen = S.gen;
    const c = await K('curvature', S.smooth, 0.05);
    if (gen !== S.gen) return null;
    S.curv = c;
    const n = c.k1.length;
    $('curv-stats').innerHTML = `k1 <b>${fmt(Math.min(...c.k1), 2)} … ${fmt(Math.max(...c.k1), 2)}</b> · k2 <b>${fmt(Math.min(...c.k2), 2)} … ${fmt(Math.max(...c.k2), 2)}</b>\n` +
      `usable anticlastic <b>${c.anticlastic}</b> / ${n} vertices · umbilic vertices <b>${c.umbilics.length}</b> · isolated umbilics <b>${c.umbilicIndex.length}</b>` +
      (c.umbilicIndex.length ? ` (index sum ${fmt(c.umbilicIndex.reduce((a, b) => a + b, 0), 1)})` : '') + ` · ${c.ms} ms`;
  }
  return S.curv;
}

// Which plugin component each web control runs — shown as an icon + name
// under the chip rows so the app reads as a front end of the Grasshopper tab.
const GH_MODE = {
  shaded: null, K: ['GaussianCurvature', 'Gaussian Curvature'], H: ['MeanCurvature', 'Mean Curvature'],
  k1: ['PrincipalCurvature', 'Principal Curvature', 'K1'], k2: ['PrincipalCurvature', 'Principal Curvature', 'K2'],
  radius: ['PrincipalCurvature', 'Principal Curvature', '1 / max |k|'], zebra: null, anticlastic: ['AsymptoticNet', 'Asymptotic Net', 'Anticlastic output'],
};
const GH_NET = {
  none: null, asymptotic: ['AsymptoticNet', 'Asymptotic Net'], conjugate: ['ConjugateNet', 'Conjugate Net'],
  geodesic: ['GeodesicNet', 'Geodesic Net', 'one family'], geodesicBoth: ['GeodesicNet', 'Geodesic Net', 'two families'],
  streamMax: ['Streamlines', 'Curvature Streamlines', 'MaxDir on'], streamMin: ['Streamlines', 'Curvature Streamlines', 'MaxDir off'],
  chebyshev: ['ChebyshevNet', 'Chebyshev Net'], isocurves: ['MeshIsocurves', 'Mesh Isocurves'],
};
function showComponent(stripId, entry) {
  const el = $(stripId); if (!el) return;
  el.classList.toggle('hidden', !entry);
  if (!entry) return;
  el.querySelector('img').src = `icons/${entry[0]}.png`;
  el.querySelector('span').innerHTML = `Grasshopper <b>${entry[1]}</b>` + (entry[2] ? ` <span class="unit">${entry[2]}</span>` : '');
}

async function applyMode() {
  const v = S.viewer;
  showComponent('gh-mode', GH_MODE[S.mode]);
  const legend = $('legend');
  v.setZebra(S.mode === 'zebra');
  $('mode-note').textContent = MODE_NOTES[S.mode];
  const needCurv = !(S.mode === 'shaded' || S.mode === 'zebra') || $('dirs').checked || $('umb').checked;
  const c = needCurv ? await ensureCurvature() : null;
  if (needCurv && !c) return;
  if (S.mode === 'shaded' || S.mode === 'zebra') { v.setColors(null); legend.classList.add('hidden'); }
  else {
    let res, title;
    if (S.mode === 'K') { res = diverging(c.k); title = 'K'; }
    else if (S.mode === 'H') { res = diverging(c.h); title = 'H'; }
    else if (S.mode === 'k1') { res = diverging(c.k1); title = 'k1'; }
    else if (S.mode === 'k2') { res = diverging(c.k2); title = 'k2'; }
    else if (S.mode === 'radius') {
      const r = c.k1.map((a, i) => 1 / Math.max(1e-9, Math.max(Math.abs(a), Math.abs(c.k2[i]))));
      const cap = 3 * S.size;
      res = sequential(r.map((x) => Math.min(x, cap)), 0, null, 0.9); title = 'ρ min';
    } else if (S.mode === 'anticlastic') {
      const cols = new Float32Array(c.k.length * 3);
      const usable = new Set(); // vertices with usable directions: d1 of the asymptotic field is not exposed, use K<0 && anticlastic count proxy
      for (let i = 0; i < c.k.length; i++) { const on = c.k[i] < 0; cols[3 * i] = on ? 0.42 : 0.9; cols[3 * i + 1] = on ? 0.62 : 0.9; cols[3 * i + 2] = on ? 0.84 : 0.88; }
      res = { colors: cols, min: 'K ≥ 0', max: 'K < 0', stops: [[0, [0.9, 0.9, 0.88]], [1, [0.42, 0.62, 0.84]]] }; title = 'anticlastic';
    }
    v.setColors(res.colors);
    $('legend-bar').style.background = legendGradient(res.stops);
    $('legend-bar').innerHTML = typeof res.min === 'number' ? legendTicks(res.min, res.max).map((t) => `<em style="left:${(100 * t.pos).toFixed(2)}%"><span>${t.label}</span></em>`).join('') : '';
    $('legend-min').textContent = typeof res.min === 'number' ? fmt(res.min, 2) : res.min;
    $('legend-max').textContent = typeof res.max === 'number' ? fmt(res.max, 2) : res.max;
    $('legend-title').textContent = title;
    legend.classList.remove('hidden');
  }
  if ($('dirs').checked && c) {
    const n = c.k1.length;
    const every = Math.max(1, Math.round(n / 900));
    v.showDirections(S.vertices, c.d1, c.d2, c.normals, every, S.stats.avgEdge * 1.4);
  } else v.hideDirections();
  if ($('umb').checked && c) {
    const flat = [];
    for (const i of c.umbilics) flat.push(S.vertices[3 * i], S.vertices[3 * i + 1], S.vertices[3 * i + 2]);
    v.showPoints('umb', flat, 'mark', 8);
    // the isolated umbilics (degenerate points of the direction field): lemons / monstars (+½) in red, stars (−½) in blue
    const lemons = [], stars = [];
    for (let i = 0; i < c.umbilicIndex.length; i++) (c.umbilicIndex[i] > 0 ? lemons : stars).push(c.umbilicPoints[3 * i], c.umbilicPoints[3 * i + 1], c.umbilicPoints[3 * i + 2]);
    if (lemons.length) v.showPoints('umbLemon', lemons, 'famB', 14); else v.clearOverlay('umbLemon');
    if (stars.length) v.showPoints('umbStar', stars, 'famA', 14); else v.clearOverlay('umbStar');
  } else { v.clearOverlay('umb'); v.clearOverlay('umbLemon'); v.clearOverlay('umbStar'); }
  v.setWireframe($('wire').checked);
  applyOpacity();
  updateRecipe();
}

// ---------------------------------------------------------------------------
// Seed and direction
// ---------------------------------------------------------------------------

// A web seeded from the border needs no seed point; the seed cross and the fill start there
function seedRelevant() { return ['asymptotic', 'conjugate', 'geodesic', 'geodesicBoth', 'streamMax', 'streamMin', 'chebyshev'].includes(S.net) && !(S.layout === 1 && S.net !== 'chebyshev'); }
function directionRelevant() { return ['geodesic', 'geodesicBoth', 'chebyshev'].includes(S.net) && seedRelevant(); }

async function updateSeedHandle() {
  const v = S.viewer;
  v.clearDirectionHandle(); v.clearOverlay('seed');
  if (!seedRelevant() || !S.vertices) return;
  let idx = S.seed;
  if (idx < 0) idx = await K('nearestVertex', S.center[0], S.center[1], S.center[2]);
  if (idx < 0) return;
  const p = [S.vertices[3 * idx], S.vertices[3 * idx + 1], S.vertices[3 * idx + 2]];
  S.seedPoint = p;
  const c = await ensureCurvature();
  S.seedNormal = c ? [c.normals[3 * idx], c.normals[3 * idx + 1], c.normals[3 * idx + 2]] : [0, 0, 1];
  $('seed-label').textContent = S.seed >= 0 ? `vertex ${S.seed}` : `auto (vertex ${idx})`;
  if (directionRelevant()) v.setDirectionHandle(p, S.seedNormal, S.dir, 0.12 * S.size);
  else v.showPoints('seed', p, 'seed', 11);
}

// ---------------------------------------------------------------------------
// Nets
// ---------------------------------------------------------------------------

function spacingAbs() { return pct(+$('spacing').value); }
function updateSpacingReadout() {
  $('spacing-out').textContent = fmt(spacingAbs(), 3);
  $('edge-out').textContent = fmt(pct(+$('edge').value), 3);
}

function netOptions() {
  return {
    spacing: spacingAbs(), step: 0, continuous: $('continuous').checked, maxCurves: 300,
    seed: S.seed, direction: S.dir, edgeLength: pct(+$('edge').value), count: +$('count').value,
    angleDeg: +$('famangle').value, levels: +$('levels').value, field: $('isofield').value,
    minAngle: +$('minangle').value, fromBorder: $('fromborder').checked, borderAngle: +$('borderangle').value, jacobi: $('jacobi').checked,
    layout: S.net === 'asymptotic' ? S.layout : (S.layout === 3 ? 1 : S.layout),
    symmetry: +$('symmetry').value,
  };
}

async function traceNet() {
  const v = S.viewer;
  clearTimeout(netTimer);
  S.lath = null; S.selected = null; S.lathUtil = null; S.aag = null;
  dropResults(); applyOpacity(); showUtilLegend(false);
  $('lath-result').classList.add('hidden');
  $('laths-stats').textContent = ''; $('aag-stats').classList.add('hidden');
  v.clearOverlay('sweepAll');
  S.panels = null; v.clearOverlay('panels'); v.clearOverlay('panelsEdges'); $('panels-stats').classList.add('hidden');
  $('net-note').textContent = NET_NOTES[S.net];
  showComponent('gh-net', GH_NET[S.net]);
  $('famB-row').classList.toggle('hidden', ['geodesic', 'streamMax', 'streamMin', 'isocurves'].includes(S.net));
  clearNetDecor();
  if (S.net === 'none') {
    v.clearCurves(); v.clearOverlay('ends'); S.netData = null; showKey();
    $('net-stats').textContent = ''; $('net-warn').classList.add('hidden'); $('hud-net').textContent = ''; $('quality').classList.add('hidden'); $('spacing-count').textContent = '';
    $('end-legend')?.classList.add('hidden');
    await updateSeedHandle(); updateRecipe(); return;
  }
  if (!S.stats || S.loading) return; // the pending shape load traces the net itself
  const gen = S.gen, era = S.era; // a later trace of the same surface makes this one void too
  if (!v.carried) v.ghostCurves(true);
  await withBusy('tracing…', async () => {
    let d;
    try { d = await K('net', S.net, netOptions()); }
    catch (e) { if (gen !== S.gen || era !== S.era) return; $('net-warn').textContent = String(e.message || e); $('net-warn').classList.remove('hidden'); v.clearCurves(); return; }
    if (gen !== S.gen || era !== S.era) return;
    S.netData = d;
    const showG = !!d.web && $('diagonals').checked && d.g?.length > 0;
    await K('useDiagonals', showG);
    showResult('net');
    // the guide's nodes (layout 4): every node carries a crossing of both families
    if (d.guideNodes?.length) v.showPoints('guide', d.guideNodes, 'ink', 5); else v.clearOverlay('guide');
    showEndMarkers();
    showAngleMap(); showIsoLabels();
    const closed = S.stats.boundaryVertices === 0;
    $('net-stats').innerHTML = netStats(d);
    $('spacing-count').textContent = `${d.countA + d.countB} laths`;
    const warns = [...d.warnings, ...(d.web?.notes || [])];
    $('net-warn').textContent = warns.join(' ');
    $('net-warn').classList.toggle('hidden', warns.length === 0);
    $('hud-net').textContent = `${S.net}${d.web ? ' web' : ''} · ${d.countA + d.countB} laths · ${d.ms} ms`;
    drawQuality(d, closed);
    await updateSeedHandle();
    showNetParams();
    if ($('colorutil').checked || $('solid').checked) await runLathAll();
    if ($('panels').checked && !$('panels-row').classList.contains('hidden')) await runPanels(false);
    updateRecipe();
    if (gen === S.gen && era === S.era) await follow();
  });
}

// ---------------------------------------------------------------------------
// Panels: the faces between the laths and their planarity (Net Topology → Mesh,
// Planarity; Planarize Mesh). Liu, Pottmann, Wallner, Yang & Wang 2006: planar
// quad meshes are discrete conjugate nets — curvature lines give nearly planar
// panels, asymptotic directions the skewest ones.
// ---------------------------------------------------------------------------

const PANEL_RED = 0.01; // Zadravec et al. 2010 colour their faces red from this planarity

function panelsDisabled() { return S.net === 'none' || $('panels-row').classList.contains('hidden'); }

async function runPanels(planarize) {
  const v = S.viewer;
  if (!$('panels').checked || panelsDisabled() || !S.netData) {
    S.panels = null; v.clearOverlay('panels'); v.clearOverlay('panelsEdges'); $('panels-stats').classList.add('hidden');
    netLegend(); updateRecipe(); return;
  }
  const gen = S.gen;
  await withBusy(planarize ? 'planarizing the panels…' : 'panels…', async () => {
    const r = await K('panels', { planarize: !!planarize, fixBorder: $('panels-fixborder').checked, iterations: 300, diagonals: !!S.netData.web && $('diagonals').checked });
    if (gen !== S.gen) return;
    const el = $('panels-stats'); el.classList.remove('hidden');
    if (r.error) { el.innerHTML = `<span class="bad">${r.error}</span>`; v.clearOverlay('panels'); v.clearOverlay('panelsEdges'); S.panels = null; return; }
    S.panels = r; r.planarized = !!planarize && r.planarizedVertices.length > 0;
    const verts = r.planarized ? r.planarizedVertices : r.vertices;
    const pl = r.planarized ? r.planarizedPlanarity : r.planarity;
    v.showFaces('panels', verts, r.faces, pl.map((x) => utilizationColor(x / PANEL_RED)), 0.85);
    netLegend();
    const mm = (x) => fmt(x * toMetres() * 1000, 1);
    const n = r.faces.length;
    const kind = { asymptotic: 'asymptotic net — self-conjugate: the skewest panels a surface has', conjugate: 'curvature lines — a conjugate net: panels planar to second order', geodesicBoth: 'geodesic net — conjugate only by accident', chebyshev: 'Chebyshev net — conjugate only by accident' }[S.net] || '';
    let s = `<b>${n}</b> panels: ${r.quads} quads · ${r.triangles} triangles · ${r.polygons} polygons · <b>${fmt(100 * r.planarShare, 0)} %</b> planar (≤ ${PANEL_RED}) · planarity mean <b>${fmt(r.meanPlanarity, 4)}</b> max <b>${fmt(r.maxPlanarity, 4)}</b> · deviation up to <b>${mm(r.maxDeviation)} mm</b> · ${r.ms} ms`;
    if (kind) s += `
${kind}`;
    if (r.planarized) {
      const flat = r.planarizedMaxDeviation * toMetres() * 1000 < 1;
      s += `
planarized (${r.planarizeIterations} iterations, ${r.fixedNodes ? `${r.fixedNodes} border nodes held` : 'every node free'}): deviation <b>${mm(r.maxDeviation)} → ${mm(r.planarizedMaxDeviation)} mm</b> · nodes moved <b>${mm(r.meanMove)} mm</b> mean, <b>${mm(r.maxMove)} mm</b> max · up to <b>${mm(r.maxOffSurface)} mm</b> off the surface` +
        (flat ? ' <span class="ok">✓ every panel flat</span>' : ` <span class="bad">— not flat after ${r.planarizeIterations} iterations: these panels only flatten by leaving the surface${r.fixedNodes ? ', and with the border held there is no planar solution at all' : ''} (Liu et al. 2006 §2: planar quads need a conjugate net)</span>`);
    }
    el.innerHTML = s;
    updateRecipe();
  });
}

/** The figures of a net; the ones in metres follow the span, the locked nodes the lock angle. */
function netStats(d) {
  let s = `A <b>${d.countA}</b>${d.countB ? ` · B <b>${d.countB}</b>` : ''} laths · length <b>${fmt(d.minLength, 2)} … ${fmt(d.maxLength, 2)}</b>` +
    (d.resolvedSpacing ? ` · spacing <b>${fmt(d.resolvedSpacing, 3)}</b> (${fmt(d.resolvedSpacing * toMetres(), 2)} m)` : '') + ` · ${d.ms} ms`;
  if (d.crossings) s += `\ncrossings <b>${d.crossings.count}</b> · angles <b>${fmt(d.crossings.minAngle, 1)}° … ${fmt(d.crossings.maxAngle, 1)}°</b> · T-junctions <b>${d.crossings.tJunctions}</b>`;
  if (d.chebyshev) {
    const c = d.chebyshev, lock = +$('lockangle').value;
    const locked = lockedNodes(c, lock);
    s += `\nshear angles <b>${fmt(c.minAngle, 1)}° … ${fmt(c.maxAngle, 1)}°</b> at ${c.nodeCount} nodes · <b>${locked}</b> locked (outside ${lock}° … ${180 - lock}°)` +
      `\ncurvature read from the cells (Hazzidakis): ∬K dA = <b>${fmt(c.totalCurvature, 3)}</b> over ${c.cellCount} cells = ${fmt(100 * Math.abs(c.totalCurvature) / (2 * Math.PI), 1)} % of the 2π a single net can cover`;
  }
  if (d.curveLevels?.length) s += `\n${d.levelValues.length} levels <b>${fmt(d.levelValues[0], 3)} … ${fmt(d.levelValues[d.levelValues.length - 1], 3)}</b> · ${d.countA} curves`;
  if (d.web) {
    const w = d.web;
    const sym = w.rotational ? 'surface of revolution (rotational AAG web)' : w.symmetry > 1 ? `${w.symmetry}-fold — one sector traced, the rest rotated (nodes repeat within ${fmt(w.symmetryError * toMetres() * 1000, 1)} mm)` : 'none used';
    s += `\nweb: <b>${w.nodes}</b> nodes · <b>${w.quads}</b> quads · ${w.singular ? `singular seed with <b>${w.rays}</b> rays` : 'regular seed'} · symmetry: <b>${sym}</b>`;
    s += `\ndiagonals: geodesic error ${fmt(w.diagonalError[0], 3)} (G) / ${fmt(w.diagonalError[1], 3)} — |kg|·spacing, 0 = geodesic`;
  }
  return s;
}

function traceNetStatsOnly() {
  if (!S.netData) return;
  $('net-stats').innerHTML = netStats(S.netData);
  if (S.aag) $('aag-stats').innerHTML = aagStats(S.aag);
  if (S.lath && S.selected) analyseSelected();
}

function currentFamilies() {
  const d = S.netData; if (!d) return { a: [], b: [], g: [] };
  if (S.aag) return { a: S.aag.a, b: S.aag.b, g: S.aag.g };
  const showG = !!d.web && $('diagonals').checked;
  return { a: d.a, b: d.b, g: showG ? (d.g || []) : [] };
}

function drawNetCurves() {
  const v = S.viewer, f = currentFamilies();
  v.setCurves(f.a, f.b, { familyG: f.g });
  v.setFamilyVisible('A', $('famA').checked); v.setFamilyVisible('B', $('famB').checked); v.setFamilyVisible('G', $('famG').checked);
  $('famG-row').classList.toggle('hidden', !f.g.length);
  reselect();
}

/** The curves are new objects after every redraw: the selected lath is found again by its family and number. */
function reselect() {
  const old = S.selected; if (!old) return;
  S.selected = S.viewer.curveObjects.find((o) => o.family === old.family && o.index === old.index) || null;
  S.viewer.selectCurve(S.selected);
  if (S.selected && S.selected.points !== old.points) analyseSelected(); // the same lath in another position
}

/** The colour bar of the net itself: the panels' if they are drawn, else the laths' strain if they are coloured by it. */
function netLegend() {
  if (S.panels) showUtilLegend(true, `panel planarity · 1 = ${PANEL_RED} (visibly skew)`);
  else showUtilLegend(!!S.lathUtil && $('colorutil').checked, 'lath strain utilization · 1 = limit');
}

function showCrossings() {
  const x = S.netData?.crossings;
  if (x && $('crossings').checked) S.viewer.showPoints('crossings', x.points, 'ink', 3.5); else S.viewer.clearOverlay('crossings');
}

// ---------------------------------------------------------------------------
// What the model shows: the net, or one result at a time. Every result is
// drawn from here and takes the others off, so the colours on screen always
// belong to the legend under them.
// ---------------------------------------------------------------------------

const RESULTS = { net: 'the net, with its lath colours and panels', pieces: 'the laths cut into pieces', structure: 'stress, supports and the deformed net', motion: 'the moving net at the chosen fold' };
const NET_LAYERS = ['ends', 'guide', 'cells', 'panels', 'panelsEdges', 'sweepAll'];
const RESULT_LAYERS = ['pieceA0', 'pieceA1', 'pieceB0', 'pieceB1', 'pieceG0', 'pieceG1', 'cuts', 'notches', 'supports', 'deformed', 'design'];

const hasResult = (kind) => ({ net: !!S.netData, pieces: !!S.pieces, structure: !!S.frame, motion: !!S.kin })[kind];

function showResult(kind) {
  if (S.recording && !S.recording.done) return; // the clip keeps the motion it is recording
  if (!hasResult(kind)) kind = 'net';
  const v = S.viewer, was = S.show;
  S.show = kind;
  stopKinetics();
  for (const t of RESULT_LAYERS) v.clearOverlay(t);
  for (const t of NET_LAYERS) v.setOverlayVisible(t, kind === 'net');
  $('clegend').classList.toggle('hidden', !(kind === 'net' && S.netData?.chebyshev && $('anglemap').checked));
  if (kind === 'motion') {
    // the deployment: the design as a dashed ghost in ink, aligned onto the deployed kit, so the eye reads the miss
    if (S.kin.designA?.length) v.showPolylines('design', [...S.kin.designA, ...S.kin.designB], 'ink', 1.0, true);
    showKinState(S.kinShown); drawKinPlot();
  } else {
    drawNetCurves(); applyOpacity();
    if (kind === 'net') { showCrossings(); if (S.lathUtil && $('colorutil').checked) colourLaths(S.lathUtil); netLegend(); }
    if (kind === 'pieces') { drawPieces(); showUtilLegend(false); }
    if (kind === 'structure') {
      v.showPoints('supports', S.frame.supportPoints, 'ink', 10);
      colourLaths(S.frame.lathUtilization, `frame stress utilization · peak ${fmt(S.frame.maxUtilization, 2)} · 1 = allowable`);
      showDeformed();
    }
  }
  if (was !== kind) $('hud-hover').textContent = '';
  showSwitch(); showKey(); markOld(); updateExports();
  if (S.busy <= 0) describeModel();
}

/** The key names the family colours, so it is there while the laths wear them: not under strain, stress or an empty net. */
function showKey() {
  const f = currentFamilies(), had = document.activeElement?.dataset?.fam;
  const painted = S.show === 'structure' || (S.show === 'motion' && S.kinColour !== 'off') || (S.show === 'net' && !!S.lathUtil && $('colorutil').checked);
  $('key').classList.toggle('hidden', !S.netData || painted);
  const green = { seed: seedRelevant(), start: seedRelevant() && !directionRelevant(), knob: directionRelevant() }; // the help lists only what this net has
  $('help').querySelectorAll('[data-help]').forEach((e) => e.classList.toggle('hidden', !green[e.dataset.help]));
  if (!S.netData) { $('help-what').textContent = ''; return; }
  $('key-fams').innerHTML = keyButtons([['A', f.a], ['B', f.b], ['G', f.g]].map(([id, c]) => ({ id, count: c.length, on: $('fam' + id).checked })), S.net === 'isocurves' ? 'curve' : 'lath');
  if (had) $('key-fams').querySelector(`[data-fam=${had}]`)?.focus({ preventScroll: true }); // the button just pressed was drawn anew
  $('key-what').textContent = netWords(S.net, { diagonals: f.g.length > 0, pieces: S.show === 'pieces' });
  $('help-what').textContent = netWords(S.net, { diagonals: f.g.length > 0 });
}

function showHelp(on) {
  const held = $('help').contains(document.activeElement);
  $('help').classList.toggle('hidden', !on); $('stage').classList.toggle('helping', on);
  $('help-open').setAttribute('aria-expanded', on ? 'true' : 'false');
  if (!on && held) $('help-open').focus({ preventScroll: true });
}

/** The switch over the model: there once a result is, with the ones that are computed. */
function showSwitch() {
  const kinds = Object.keys(RESULTS).filter((k) => hasResult(k) || (k !== 'net' && isPending(k)));
  $('shown').classList.toggle('hidden', kinds.length < 2);
  $('player').classList.toggle('hidden', S.show !== 'motion'); $('stage').classList.toggle('moving', S.show === 'motion');
  $('shown').querySelectorAll('button').forEach((b) => {
    const on = b.dataset.show === S.show;
    b.classList.toggle('hidden', !kinds.includes(b.dataset.show)); b.classList.toggle('on', on); b.setAttribute('aria-pressed', on ? 'true' : 'false');
  });
}

/**
 * Results belong to the laths they were computed on: when those change they go, from the panel and from the model.
 * What there was is remembered while the shape stays the same, so that the new laths can have it too (follow).
 */
function dropResults() {
  stopKinetics();
  S.era++; // a solve still under way on the old laths is discarded when it lands
  const same = S.solvedOn === S.shape, had = Object.keys(SOLVES).filter((k) => SOLVES[k].result()), was = same ? S.want : null;
  if (!same) S.took = {};
  if (same && (had.length || was)) {
    const show = S.show !== 'net' ? S.show : S.left || was?.show || null;
    S.want = { kinds: new Set([...had, ...(was?.kinds || [])]), show, fold: S.kin ? S.kinShown / Math.max(1, S.kin.states.length - 1) : was?.fold ?? 1 };
  } else S.want = null;
  S.left = null;
  S.joints = null; S.pieces = null; S.frame = null; S.kin = null; S.kit = null; S.show = 'net';
  for (const id of ['pieces-result', 'kin-result', 'kit-result', 'kitzip']) $(id).classList.add('hidden');
  $('frame-stats').textContent = '';
  for (const t of RESULT_LAYERS) S.viewer.clearOverlay(t);
  showSwitch(); markOld();
}

/** The surface recedes behind a moved net, and a little behind an optimised one, whose nodes sit a few mm off it. */
function applyOpacity() {
  const most = S.show === 'motion' ? 1 - 0.82 * Math.min(1, S.kinAt) : S.aag ? 0.45 : 1;
  S.viewer.setMeshOpacity(Math.min(most, surfaceOpacity()));
}

// ---------------------------------------------------------------------------
// Results follow the settings they were solved with: the section, the span,
// the loads. The one on the model, or the one whose own settings are touched,
// is solved again at once when that is quick; any other says that it is old.
// ---------------------------------------------------------------------------

const SOLVES = {
  pieces: { options: () => piecesOptions(), result: () => S.pieces, run: (live = true) => runPieces(live), button: 'piecesrun', figures: ['pieces-result'] },
  structure: { options: () => frameOptions(), result: () => S.frame, run: (live = true) => runFrame(live), button: 'frame', figures: ['frame-stats'] },
  motion: { options: () => kinOptions(), result: () => S.kin, run: (live = true) => runKinetics(live), button: 'kinrun', figures: ['kin-stats', 'kin-plot'] },
  kit: { options: () => kitOptions(), result: () => S.kit, run: () => runKit(), button: 'kitrun', figures: ['kit-result'] },
};
const costOf = (kind) => kind === 'motion' ? `motion ${S.drive}` : kind; // a deployment takes far longer than a press
const isOld = (kind) => { const w = SOLVES[kind]; return !!w?.result() && JSON.stringify(w.options()) !== S.solved[kind]; };
const lathCount = () => { const f = currentFamilies(); return f.a.length + f.b.length + f.g.length; };
/** Whether solving again counts as immediate: the last time, scaled up for a net with more laths (its joints grow with the square, a solve faster still). */
const isQuick = (kind) => { const t = S.took[costOf(kind)]; return !!t && t.ms * Math.max(1, lathCount() / t.laths) ** 3 <= S.liveMs; };
/** A result the last net had and this one does not have yet. */
const isPending = (kind) => !!S.netData && !!S.want?.kinds.has(kind) && !SOLVES[kind].result() && (kind !== 'motion' || S.net === 'asymptotic');

/** After a new net: the result that was on the model is solved for it and shown again, if that is quick; the others wait on their switch. */
async function follow() {
  const w = S.want, kind = w?.show;
  if (!kind || !isPending(kind) || !isQuick(kind) || (S.recording && !S.recording.done)) return;
  if (kind === 'structure' && $('supports').value === 'picked' && !S.picked.length) return; // the picked supports went with the old mesh
  try { await bring(kind); } catch (e) { if (e.message !== 'cancelled') throw e; }
}

/** Solves a pending result and puts it on the model, a motion at the fold it stood at. */
async function bring(kind) {
  if (S.loading) return; // the kernel already holds the next shape: its own net comes
  const w = S.want, era = S.era, gen = S.gen;
  try { await SOLVES[kind].run('show'); }
  catch (e) { w.show = null; throw e; } // stopped by the visitor: not again by itself
  if (era !== S.era || gen !== S.gen) return; // yet another net or shape: its own turn
  w.show = null;
  if (!SOLVES[kind].result()) { w.kinds.delete(kind); markOld(); showSwitch(); say(`No ${kind} for this net: the panel says why`); }
}

/** Calls the kernel for a result and notes the settings and the time; null when the laths changed meanwhile. */
async function solve(kind, opts) {
  const gen = S.gen, era = S.era, cost = costOf(kind), t = performance.now();
  const r = await K(kind === 'structure' ? 'frame' : kind === 'motion' ? 'kinetics' : kind, opts);
  if (gen !== S.gen || era !== S.era) return null;
  S.solved[kind] = JSON.stringify(opts); S.took[cost] = { ms: performance.now() - t, laths: lathCount() }; S.solvedOn = S.shape;
  return r;
}

/** Says beside every old result, on its switch and in the legend that its settings have changed. */
function markOld() {
  for (const [kind, w] of Object.entries(SOLVES)) {
    const gone = isPending(kind), old = gone || isOld(kind), note = $(`${kind}-old`), press = `Press “${$(w.button).textContent}” to update it.`;
    const text = gone ? `Out of date: the net changed since this was computed. ${press}` : old ? `Out of date: the settings changed since this was computed. ${press}` : '';
    if (note.textContent !== text) note.textContent = text;
    for (const id of w.figures) $(id).classList.toggle('old', old);
    const b = $('shown').querySelector(`[data-show=${kind}]`);
    if (b) { b.classList.toggle('old', old); b.title = `Show ${RESULTS[kind]}${old ? ' (out of date)' : ''}`; }
  }
  $('kitzip').disabled = isOld('kit'); // never cut from a kit of other settings
  $('ulegend-old').classList.toggle('hidden', !isOld(S.show));
}

let refreshing = false, touched = null;
/** After a change of the settings; `block` is the result whose own settings changed, if any. */
async function refresh(block = null) {
  touched = SOLVES[block] ? block : touched;
  markOld();
  if (refreshing) return; // the round under way sees the new settings too
  if (S.loading || (S.recording && !S.recording.done)) { touched = null; return; }
  const next = () => [touched, S.show].find((k) => k && isOld(k) && isQuick(k));
  if (touched !== S.show && RESULTS[touched] && next() === touched) showResult(touched);
  refreshing = true;
  try {
    for (let k = next(); k && !S.loading; k = next()) await SOLVES[k].run();
  } catch (e) { if (e.message !== 'cancelled') throw e; } finally { refreshing = false; touched = null; markOld(); }
}

function showUtilLegend(on, title = 'lath utilization · 1 = limit') {
  $('ulegend').classList.toggle('hidden', !on);
  if (on) { $('ulegend-bar').style.background = legendGradient(UTIL_STOPS); $('ulegend-bar').innerHTML = legendTicks(0, 1.3).map((t) => `<em style="left:${(100 * t.pos).toFixed(2)}%"><span>${t.label}</span></em>`).join(''); $('ulegend-title').textContent = title; }
}

function colourLaths(utils, title) {
  showUtilLegend(true, title);
  const f = currentFamilies();
  const na = f.a.length, nb = f.b.length;
  S.viewer.colorCurves(utils.slice(0, na).map(utilizationColor), utils.slice(na, na + nb).map(utilizationColor), utils.slice(na + nb).map(utilizationColor));
}

function aagStats(r) {
  const good = r.geodesicError < 1 && r.starError < 1;
  return `AAG web · ${r.iterations} iterations · ${r.ms} ms\n` +
    `geodesic diagonals <b>${fmt(r.initialGeodesicError, 1)}° → ${fmt(r.geodesicError, 2)}°</b> · asymptotic stars <b>${fmt(r.initialStarError, 2)}° → ${fmt(r.starError, 2)}°</b>\n` +
    `surface moved <b>${fmt(r.meanDeviation * toMetres() * 1000, 1)} mm</b> mean · <b>${fmt(r.maxDeviation * toMetres() * 1000, 1)} mm</b> max` +
    (good ? ' <span class="ok">✓ every slat straight and flat</span>' : ' <span class="bad">— this surface carries no AAG web close to it; try a surface of revolution or a coarser spacing</span>');
}

async function runAag() {
  if (!S.netData?.web) { $('aag-stats').textContent = 'Trace a symmetric asymptotic web first.'; $('aag-stats').classList.remove('hidden'); return; }
  const gen = S.gen;
  await withBusy('optimising the AAG web…', async () => {
    const r = await K('aag', { iterations: 16, proximity: 0.3, family: 0 });
    if (gen !== S.gen) return;
    const el = $('aag-stats'); el.classList.remove('hidden');
    if (r.error) { el.innerHTML = `<span class="bad">${r.error}</span>`; return; }
    S.aag = r; $('diagonals').checked = true;
    S.lathUtil = null;
    dropResults(); showResult('net');
    el.innerHTML = aagStats(r);
    if ($('colorutil').checked || $('solid').checked) await runLathAll();
    updateRecipe();
    await follow();
  });
}

// ---------------------------------------------------------------------------
// Chebyshev angle map and isocurve labels
// ---------------------------------------------------------------------------

function lockedNodes(c, lock) { let n = 0; for (const w of c.angles) if (w >= 0 && (w < lock || w > 180 - lock)) n++; return n; }

/** Colour of a node angle: blue closing, white square, red opening, saturated at the lock angle, black beyond it. */
function shearColor(w, lock) {
  if (!(w >= 0)) return [0.6, 0.6, 0.6];
  if (w < lock || w > 180 - lock) return [0.04, 0.04, 0.04];
  const t = 0.5 + 0.5 * Math.max(-1, Math.min(1, (w - 90) / Math.max(1e-9, 90 - lock)));
  // the diverging ramp of the colour maps: neon blue – white – neon red
  const stops = [[0.00, [0.10, 0.12, 0.85]], [0.25, [0.45, 0.52, 1.00]], [0.50, [0.97, 0.97, 0.97]], [0.75, [1.00, 0.45, 0.55]], [1.00, [0.85, 0.05, 0.20]]];
  for (let i = 1; i < stops.length; i++) if (t <= stops[i][0]) {
    const [t0, c0] = stops[i - 1], [t1, c1] = stops[i], u = (t - t0) / (t1 - t0);
    return [c0[0] + (c1[0] - c0[0]) * u, c0[1] + (c1[1] - c0[1]) * u, c0[2] + (c1[2] - c0[2]) * u];
  }
  return stops[stops.length - 1][1];
}

function showAngleMap() {
  const v = S.viewer, c = S.netData?.chebyshev;
  const on = !!c && S.net === 'chebyshev' && $('anglemap').checked;
  $('clegend').classList.toggle('hidden', !on);
  if (!on) { v.clearOverlay('cells'); return; }
  const lock = +$('lockangle').value;
  v.showCells('cells', c.nodes, c.quads, Array.from(c.angles, (w) => shearColor(w, lock)));
  $('clegend-min').textContent = `${lock}°`; $('clegend-max').textContent = `${180 - lock}°`;
  $('clegend-bar').style.background = legendGradient([[0, [0.10, 0.12, 0.85]], [0.25, [0.45, 0.52, 1.00]], [0.5, [0.97, 0.97, 0.97]], [0.75, [1.00, 0.45, 0.55]], [1, [0.85, 0.05, 0.20]]]);
  const locked = lockedNodes(c, lock);
  $('clegend-title').textContent = `shear angle · 90° = square cell · ${locked ? `${locked} nodes locked (black)` : 'none locked'}`;
}

/** One label per isocurve, at the point nearest its arc-length midpoint. */
function showIsoLabels() {
  const v = S.viewer, d = S.netData;
  const on = !!d?.curveLevels?.length && S.net === 'isocurves' && $('isolabels').checked;
  if (!on) { v.clearLabels('iso'); return; }
  const items = [];
  // enough decimals to tell neighbouring levels apart
  const digits = Math.max(1, Math.min(5, 1 - Math.floor(Math.log10(Math.max(1e-12, Math.abs(d.levelValues[d.levelValues.length - 1] - d.levelValues[0]) / Math.max(1, d.levelValues.length))))));
  d.a.forEach((pts, i) => {
    if (pts.length < 2) return;
    let total = 0; const acc = [0];
    for (let k = 1; k < pts.length; k++) { total += Math.hypot(pts[k][0] - pts[k - 1][0], pts[k][1] - pts[k - 1][1], pts[k][2] - pts[k - 1][2]); acc.push(total); }
    // walk along each curve by a golden-ratio fraction of its length so the labels of nested
    // loops (which all start at the same seam) spread around instead of stacking
    const target = total * ((0.5 + 0.618034 * i) % 1);
    let k = 0; while (k + 1 < acc.length && acc[k + 1] < target) k++;
    items.push({ p: pts[k], text: (+d.curveLevels[i]).toFixed(digits), level: d.curveLevels[i] });
  });
  v.showLabels('iso', items.slice(0, 400));
}

function clearNetDecor() { S.viewer.clearOverlay('cells'); S.viewer.clearLabels('iso'); $('clegend').classList.add('hidden'); }

// The markers in the viewport, explained next to the numbers: only the
// kinds that are actually there, plus the seed knob (which is always there
// for the seeded nets). The quality card keeps the counts.
function renderEndLegend(d) {
  const el = $('end-legend'); if (!el) return;
  const items = [];
  if (d?.endClasses?.length) {
    const counts = [0, 0, 0, 0];
    for (const c of d.endClasses) counts[c] = (counts[c] || 0) + 1;
    for (let k = 1; k < END_CLASS.length; k++) if (counts[k]) items.push(`<div><i style="background:var(--${END_CLASS[k].role})"></i><b>${counts[k]} end${counts[k] > 1 ? 's' : ''} ${END_CLASS[k].name}</b> — ${END_CLASS[k].what}</div>`);
  }
  if (seedRelevant()) items.push(`<div><i class="knob" style="background:var(--seed)"></i><b>seed</b> — the green dot is where the net starts (shift-click the surface to move it)${directionRelevant() ? '; the knob on the ring sets the first direction (drag it)' : ''}</div>`);
  if ($('crossings').checked && d?.crossings) items.push('<div><i style="background:var(--ink)"></i><b>crossings</b> — where the two families meet (joints)</div>');
  el.innerHTML = items.join('');
  el.classList.toggle('hidden', items.length === 0);
}

function showEndMarkers() {
  const d = S.netData; const v = S.viewer;
  renderEndLegend(d);
  if (!d || !d.endPoints?.length) { v.clearOverlay('ends'); return; }
  const pts = [], roles = [];
  for (let i = 0; i < d.endClasses.length; i++) {
    const cls = END_CLASS[d.endClasses[i]];
    if (!cls.role) continue; // border ends need no marker
    pts.push(d.endPoints[3 * i], d.endPoints[3 * i + 1], d.endPoints[3 * i + 2]);
    roles.push(cls.role);
  }
  v.showPoints('ends', pts, 'mark', 7, roles);
}

function drawHistogram(canvas, bins, color, marker = null) {
  const dpr = Math.min(2, window.devicePixelRatio || 1);
  const w = canvas.clientWidth, h = canvas.clientHeight;
  canvas.width = Math.round(w * dpr); canvas.height = Math.round(h * dpr);
  const ctx = canvas.getContext('2d'); ctx.setTransform(dpr, 0, 0, dpr, 0, 0); ctx.clearRect(0, 0, w, h);
  const max = Math.max(1, ...bins);
  const bw = w / bins.length;
  bins.forEach((b, i) => { const bh = (b / max) * (h - 6); ctx.fillStyle = color; ctx.fillRect(i * bw + 1, h - bh, bw - 2, bh); });
  if (marker != null) { ctx.strokeStyle = getComputedStyle(document.documentElement).getPropertyValue('--ink'); ctx.setLineDash([3, 2]); ctx.beginPath(); ctx.moveTo(marker * w, 0); ctx.lineTo(marker * w, h); ctx.stroke(); ctx.setLineDash([]); }
}

function drawQuality(d, closed) {
  const q = $('quality');
  const hasW = d.widths && d.widths.histogram?.length, hasA = d.angleHistogram?.length && d.crossings;
  if (!hasW && !hasA) { q.classList.add('hidden'); return; }
  q.classList.remove('hidden');
  const famColor = getComputedStyle(document.documentElement).getPropertyValue('--famA').trim();
  if (hasW) {
    $('q-width-txt').textContent = `${fmt(d.widths.min, 2)} … ${fmt(d.widths.max, 2)} · mean ${fmt(d.widths.mean / (d.resolvedSpacing || 1), 2)} × spacing · variation ${(d.widths.cv * 100).toFixed(0)} %`;
    drawHistogram($('q-width'), d.widths.histogram, famColor, 0.5);
  } else { $('q-width-txt').textContent = 'n/a'; drawHistogram($('q-width'), [0], famColor); }
  if (hasA) {
    $('q-angle-txt').textContent = `${fmt(d.crossings.minAngle, 0)}° … ${fmt(d.crossings.maxAngle, 0)}°`;
    drawHistogram($('q-angle'), d.angleHistogram, getComputedStyle(document.documentElement).getPropertyValue('--famB').trim());
  } else { $('q-angle-txt').textContent = 'one family'; drawHistogram($('q-angle'), [0], famColor); }
  const e = d.ends;
  const rows = [[`border`, e.border, null], [`K = 0 line`, e.regionEdge, END_CLASS[1].role], [`on a neighbour (T)`, e.onCurve, END_CLASS[2].role], [closed ? 'step limit' : 'floating', e.floating, END_CLASS[3].role], ['closed loops', e.closed, null]];
  $('q-ends').innerHTML = rows.filter((r) => r[1] > 0 || r[0] === 'border').map(([n, c, col]) => `<div>${col ? `<i style="background:var(--${col})"></i>` : '<i style="background:var(--line)"></i>'}${n}: <b>${c}</b></div>`).join('');
  $('q-build-txt').textContent = S.lathUtil ? `${Math.round(100 * S.lathUtil.filter((u) => u <= 1).length / S.lathUtil.length)} %` : '—';
  $('q-build').innerHTML = S.lathUtil ? `<i style="width:${Math.round(100 * S.lathUtil.filter((u) => u <= 1).length / S.lathUtil.length)}%"></i>` : '';
}

function showNetParams() {
  document.querySelectorAll('#net-params [data-for]').forEach((el) => {
    el.classList.toggle('hidden', !el.dataset.for.split(' ').includes(S.net));
  });
  // the symmetric web is an asymptotic layout
  document.querySelectorAll('#layouts [data-only]').forEach((b) => b.classList.toggle('hidden', !b.dataset.only.split(' ').includes(S.net)));
  const effLayout = S.net === 'asymptotic' ? S.layout : (S.layout === 3 ? 1 : S.layout);
  document.querySelectorAll('#layouts button').forEach((b) => b.classList.toggle('on', +b.dataset.layout === effLayout));
  const web = S.net === 'asymptotic' && S.layout === 3;
  $('sym-row').classList.toggle('hidden', !web);
  $('aag-row').classList.toggle('hidden', !web);
  const geo = ['geodesic', 'geodesicBoth'].includes(S.net);
  $('borderangle-row').classList.toggle('hidden', !(geo && ($('fromborder').checked || effLayout === 1)));
  // the seed row only when a seed is used; "from the border" and Jacobi angles belong to the fill
  const seedRow = $('seed-label')?.closest('.row'); if (seedRow) seedRow.classList.toggle('hidden', !seedRelevant());
  $('fromborder').closest('.chk').classList.toggle('dim', $('fromborder').disabled = effLayout !== 0);
  $('jacobi').closest('.chk').classList.toggle('dim', $('jacobi').disabled = effLayout !== 0);
  $('continuous-row').classList.toggle('dim', $('continuous').disabled = effLayout !== 0);
}

// ---------------------------------------------------------------------------
// Laths: one section for every curve
// ---------------------------------------------------------------------------

function surfaceOpacity() { return +($('opacity')?.value ?? 1); }

function lathOpts() {
  return { width: mmToModel(+$('width').value), thickness: mmToModel(+$('thick').value), upright: $('upright').checked, maxStrain: +$('strain').value / 100, section: +($('section')?.value ?? 0), align: +($('align')?.value ?? 0) };
}

/** The marks of the laths that cross one lath, on its pattern `L`; the joints are asked for once per net. */
async function marksFor(family, index, points, L, o) {
  const era = S.era;
  if (!S.joints) { const j = jointsByLath(await K('joints')); if (era !== S.era) return []; S.joints = j; }
  return L.unrollCenter?.length > 1 ? marksOn(S.joints.get(family + index), { points, unrollCenter: L.unrollCenter, width: o.width, upright: family !== 'G' && o.upright }) : [];
}

async function analyseSelected() {
  const sel = S.selected;
  if (!sel) return;
  const o = lathOpts();
  const gen = S.gen;
  const upright = sel.family === 'G' ? false : o.upright;
  const L = await K('lath', sel.points.flat(), o.width, o.thickness, upright, o.maxStrain, false, o.section);
  if (gen !== S.gen || S.selected !== sel) return;
  L.marks = S.net === 'isocurves' || S.show === 'motion' ? [] : await marksFor(sel.family, sel.index, sel.points, L, o);
  if (gen !== S.gen || S.selected !== sel) return;
  S.lath = L;
  $('lath-result').classList.remove('hidden');
  const mk = (arr) => { let m = 0; for (const x of arr) if (Number.isFinite(x)) m = Math.max(m, Math.abs(x)); return m; };
  const m = toMetres();
  $('lath-stats').innerHTML = `family ${sel.family} #${sel.index} (${upright ? 'upright' : 'flat'}) · length <b>${fmt(L.length * m, 2)} m</b> · flat <b>${fmt(L.flatLength * m, 2)} m</b> · bow <b>${fmt(L.bow * m * 1000, 0)} mm</b>\n` +
    `max |kn| <b>${fmt(mk(L.kn) / m, 3)}</b> · max |kg| <b>${fmt(mk(L.kg) / m, 3)}</b> · max |tg| <b>${fmt(mk(L.tg) / m, 3)}</b> 1/m · peak utilization <b class="${L.buildable ? 'ok' : 'bad'}">${fmt(L.maxUtilization, 2)} ${L.buildable ? '✓ buildable' : '✗ over the strain limit'}</b>`;
  drawLathPlot($('plot'), L);
  drawUnroll($('unroll'), L);
  updateRecipe(); updateExports();
}

async function runLathAll() {
  if (!S.netData) return;
  const o = lathOpts();
  const gen = S.gen, data = S.netData, aag = S.aag;
  const sweep = $('solid').checked;
  let r;
  await withBusy(sweep ? 'sweeping every lath…' : 'checking every lath…', async () => {
    r = await K('lathAll', o.width, o.thickness, o.upright, o.maxStrain, o.section, sweep, o.align);
  });
  if (!r || gen !== S.gen || S.netData !== data || S.aag !== aag) return;
  S.lathUtil = r.utilization;
  if (sweep && r.sweepVertices.length) S.viewer.showSolid('sweepAll', r.sweepVertices, r.sweepFaces, 'solid'); else S.viewer.clearOverlay('sweepAll');
  if (S.show === 'net') showResult('net'); else S.viewer.setOverlayVisible('sweepAll', false);
  const n = r.utilization.length, m = toMetres();
  $('laths-stats').innerHTML = `<b>${n}</b> laths · total <b>${fmt(r.totalLength * m, 1)} m</b> of ${$('width').value} × ${$('thick').value} mm · buildable <b class="${r.buildable === n ? 'ok' : 'bad'}">${r.buildable} / ${n}</b> · peak utilization <b>${fmt(r.maxUtilization, 2)}</b> · ${r.ms} ms`;
  drawQuality(data, S.stats.boundaryVertices === 0);
}

// ---------------------------------------------------------------------------
// Structure
// ---------------------------------------------------------------------------

function supportCandidates() {
  // lath ends and crossings of the current net
  const f = currentFamilies(), pts = [];
  for (const l of [...f.a, ...f.b, ...f.g]) { if (l.length) { pts.push(l[0], l[l.length - 1]); } }
  const x = S.netData?.crossings?.points; if (x) for (let i = 0; i < x.length; i += 3) pts.push([x[i], x[i + 1], x[i + 2]]);
  const w = S.netData?.web?.nodePoints; if (w) for (let i = 0; i < w.length; i += 3) pts.push([w[i], w[i + 1], w[i + 2]]);
  return pts;
}

function togglePicked(p) {
  const cands = supportCandidates();
  let best = null, bd = Infinity;
  for (const c of cands) { const d = Math.hypot(c[0] - p[0], c[1] - p[1], c[2] - p[2]); if (d < bd) { bd = d; best = c; } }
  if (!best || bd > 0.06 * S.size) return;
  const i = S.picked.findIndex((q) => Math.hypot(q[0] - best[0], q[1] - best[1], q[2] - best[2]) < 1e-9);
  if (i >= 0) S.picked.splice(i, 1); else S.picked.push(best);
  showPicked(); refresh('structure');
}

function showPicked() {
  $('pick-count').textContent = S.picked.length ? `${S.picked.length} picked` : '';
  if (S.picked.length) S.viewer.showPoints('picked', S.picked.flat(), 'seed', 12); else S.viewer.clearOverlay('picked');
}

function frameOptions() {
  const o = lathOpts();
  const jsel = $('joints').value;
  return {
    width: o.width, thickness: o.thickness, shape: o.section, toMetres: toMetres(),
    lineLoad: +$('load').value * 1000, areaLoad: +$('area').value * 1000, density: +$('material').value,
    supports: $('supports').value, lowestBand: +$('band').value / 100, picked: $('supports').value === 'picked' ? S.picked.flat() : [],
    supportType: +$('suptype').value, jointStiffness: jsel === 'k' ? +$('jk').value * 1000 : +jsel,
  };
}

/** The three runs that draw take `live`: solved again after a change, they leave the model on what it shows. */
async function runFrame(live) {
  if (!S.netData) { $('frame-stats').textContent = 'Trace a net first.'; return; }
  await withBusy('solving frame…', async () => {
    const opts = frameOptions();
    const r = await solve('structure', opts);
    if (!r) return;
    S.frame = r.error ? null : r;
    if (r.error) { $('frame-stats').innerHTML = `<span class="bad">${r.error}</span>`; showResult(S.show); return; }
    const jointTxt = opts.jointStiffness < 0 ? 'rigid' : opts.jointStiffness === 0 ? 'hinged' : `k = ${fmt(opts.jointStiffness / 1000, 1)} kN·m/rad`;
    $('frame-stats').innerHTML = `nodes <b>${r.nodes}</b> · joints <b>${r.joints}</b> (${jointTxt}) · elements <b>${r.elements}</b> · supports <b>${r.supports}</b> (${opts.supportType ? 'pinned' : 'fixed'}) · ${r.ms} ms\n` +
      `load <b>${fmt(r.totalLoad / 1000, 2)} kN</b> = reactions <b>${fmt(r.reactionSum / 1000, 2)} kN</b> (equilibrium ${r.equilibriumError.toExponential(0)})\n` +
      `max deflection <b>${(r.maxDisplacement * 1000).toFixed(1)} mm</b> · peak utilization <b class="${r.maxUtilization <= 1 ? 'ok' : 'bad'}">${fmt(r.maxUtilization, 2)}</b> · max torsion <b>${fmt(r.maxTorsion, 1)} N·m</b>` +
      (r.floatingLaths ? `\n<span class="bad">${r.floatingLaths} lath${r.floatingLaths > 1 ? 's' : ''} reach no support through the net and were left out</span>` : '');
    // deformed at a readable scale: largest displacement drawn as 5 % of the size
    if (r.maxDisplacement > 0) { const k = 0.05 * S.size / (r.maxDisplacement / toMetres()); $('defscale').value = k >= 10 ? Math.round(k) : +k.toPrecision(2); }
    showResult(live === true ? S.show : 'structure');
    updateRecipe();
  });
}

function showDeformed() {
  const v = S.viewer;
  if (S.show !== 'structure' || !$('deformed').checked) { v.clearOverlay('deformed'); return; }
  const k = +$('defscale').value || 1;
  const curves = S.frame.deformed.map((pts) => pts.map((q) => [q[0] + k * q[3], q[1] + k * q[4], q[2] + k * q[5]]));
  v.showPolylines('deformed', curves, 'ink', 1.1, false);
}

// ---------------------------------------------------------------------------
// Kinetics
// ---------------------------------------------------------------------------

// Record: the motion played once there and back (held at both ends), captured from the viewport
// canvas with MediaRecorder and downloaded — the clip to share, no screen recorder needed
function recordingMime() {
  if (typeof MediaRecorder === 'undefined' || !HTMLCanvasElement.prototype.captureStream) return null;
  for (const m of ['video/webm;codecs=vp9', 'video/webm;codecs=vp8', 'video/webm', 'video/mp4;codecs=avc1', 'video/mp4'])
    if (MediaRecorder.isTypeSupported(m)) return m;
  return null;
}

async function recordKinetics() {
  if (!S.kin || S.recording) return;
  const mime = recordingMime(); if (!mime) return;
  showResult('motion');
  const last = S.kin.states.length - 1, hold = 700;
  // time → place in the motion: held at the start, there, held, back, held
  const at = (ms) => last * ease(Math.max(0, Math.min(1, ms < 1.5 * hold + MOTION_MS ? (ms - hold) / MOTION_MS : (2 * hold + 2 * MOTION_MS - ms) / MOTION_MS)));
  const btn = $('krecord'), controls = ['kplay', 'kfold', 'pplay', 'pfold'].map($);
  const canvas = S.viewer.canvas;
  S.recording = { frames: 0, bytes: 0, mime, done: false };
  btn.textContent = 'recording…'; btn.disabled = true; for (const c of controls) c.disabled = true;
  S.viewer.opaqueBackground(true, getComputedStyle(document.documentElement).getPropertyValue('--bg').trim());
  const chunks = [];
  const recorder = new MediaRecorder(canvas.captureStream(30), { mimeType: mime, videoBitsPerSecond: 8e6 });
  recorder.ondataavailable = (e) => { if (e.data && e.data.size) chunks.push(e.data); };
  const stopped = new Promise((res) => { recorder.onstop = res; });
  recorder.start(250);
  const frame = () => new Promise((res) => setTimeout(res, 33));
  try {
    for (const t0 = performance.now(); ;) {
      const ms = performance.now() - t0; if (ms > 3 * hold + 2 * MOTION_MS || !S.kin) break;
      poseMotion(at(ms)); S.recording.frames++; await frame();
    }
    settleMotion(0);
  } finally {
    recorder.stop(); await stopped;
    S.viewer.opaqueBackground(false);
    btn.textContent = 'record'; btn.disabled = false; for (const c of controls) c.disabled = false;
  }
  const blob = new Blob(chunks, { type: mime.split(';')[0] });
  S.recording.bytes = blob.size; S.recording.done = true;
  const a = document.createElement('a');
  a.href = URL.createObjectURL(blob);
  a.download = `mite-motion-${S.shape}.${mime.includes('mp4') ? 'mp4' : 'webm'}`;
  document.body.appendChild(a); a.click(); a.remove();
  setTimeout(() => URL.revokeObjectURL(a.href), 10000);
}

function stopKinetics() {
  if (S.kinTimer) { cancelAnimationFrame(S.kinTimer); S.kinTimer = null; markPlaying(false); }
}

function markPlaying(on) {
  $('kplay').textContent = on ? 'pause' : 'play';
  $('player').classList.toggle('playing', on); $('pplay').setAttribute('aria-label', on ? 'Pause the motion' : 'Play the motion');
}

const MOTION_MS = 3000; // from one end of the motion to the other, however many states it has
const calm = () => matchMedia('(prefers-reduced-motion: reduce)').matches;

/** Plays the motion from the state shown: once to its end, or there and back until it is paused. */
function playMotion(once = false) {
  stopKinetics();
  const last = S.kin.states.length - 1; if (last < 1) return;
  let p = easeBack(S.kinShown / last), dir = S.kinShown < last ? 1 : -1, then = null;
  const step = (now) => {
    p += dir * Math.min(100, then === null ? 0 : now - then) / MOTION_MS; then = now; // at most 0.1 s a frame: a page left and seen again goes on where it was
    if (p >= 1 && once) { settleMotion(last); return; }
    if (p >= 1) { p = 1; dir = -1; } else if (p <= 0) { p = 0; dir = 1; }
    poseMotion(last * ease(p));
    S.kinTimer = requestAnimationFrame(step);
  };
  S.kinTimer = requestAnimationFrame(step); markPlaying(true);
}

/** Draws the mechanism at t, counted in states. Between two states the figures stay those of the nearer one. */
function poseMotion(t) {
  const r = S.kin; if (!r) return;
  const k = Math.round(t), m = between(r.states, t);
  S.kinAt = t;
  if (k !== S.kinShown) { S.kinShown = k; $('kfold').value = k; showKinText(k); drawKinPlot(); kinLegend(r.states[k]); }
  S.viewer.moveCurves(m.a, m.b); applyOpacity();
  if (m.util && r.envelope?.length && (S.kinColour || 'state') === 'state') S.viewer.colorCurves(m.util.slice(0, m.a.length).map(utilizationColor), m.util.slice(m.a.length).map(utilizationColor), null);
  showFold(t, m.fold);
}

/** Comes to rest on a solved state, the only ones with figures and files. */
function settleMotion(k) {
  stopKinetics(); if (!S.kin) return;
  $('kfold').value = k; showKinState(k); drawKinPlot(); updateExports(); describeModel();
}

function showFold(t, fold) {
  $('pfold').value = t; $('pfold-out').textContent = `fold ${fold.toFixed(2)}`; $('pfold').setAttribute('aria-valuetext', `fold ${fold.toFixed(2)}`);
}

function kinOptions() {
  const o = lathOpts();
  return { drive: S.drive, amplitude: +$('kamp').value, stiffness: +$('kstiff').value, steps: +$('ksteps').value, width: o.width, thickness: o.thickness, maxStrain: o.maxStrain, toMetres: toMetres(), rightAngles: $('ktarget').querySelector('.on')?.dataset.kt === 'right', kick: 0.5 };
}

async function runKinetics(live) {
  if (!S.netData || S.net !== 'asymptotic') { $('kin-note').textContent = 'Kinetics needs an asymptotic net (two families): pick Asymptotic in the Net block.'; return; }
  stopKinetics();
  await withBusy(S.drive === 'deploy' ? 'pressing the kit flat and deploying it…' : 'moving the mechanism…', async () => {
    const opts = kinOptions(), r = await solve('motion', opts);
    if (!r) return;
    const last = (r.states?.length || 1) - 1, at = live && S.kin ? S.kinShown / Math.max(1, S.kin.states.length - 1) : live ? S.want?.fold ?? 1 : 1; // solved again: the fold stays
    S.kin = r.error ? null : r;
    $('kin-result').classList.toggle('hidden', !S.kin);
    if (r.error) { $('kin-note').innerHTML = `<span class="bad">${r.error}</span>`; showResult(S.show); return; }
    r.metres = opts.toMetres;
    const play = !live && !calm(); // a motion just asked for is watched from its start, unless the visitor's system asks for less movement
    $('kfold').max = $('pfold').max = last; S.kinShown = play ? 0 : Math.round(at * last); $('kfold').value = S.kinShown;
    showResult(live === true ? S.show : 'motion');
    if (!live && !viewMoved()) { S.viewer.stepBack(r.states.flatMap((s) => [...s.a, ...s.b])); S.cameraHome = S.viewer.getCamera(); } // the whole motion in the picture
    if (play) playMotion(true);
    if (S.show !== 'motion') { showKinText(S.kinShown); drawKinPlot(); }
  });
}

function kinLathName(l, na) { return l < na ? `A #${l}` : `B #${l - na}`; }
const KIN_SOURCE = { kn: 'bending, kn', kg: 'bending, kg', twist: 'twist' };

/** Colour the kinetic laths by their strain utilization in state k, by the envelope over the motion, or by family. */
function colourKinLaths(st) {
  const r = S.kin, mode = S.kinColour || 'state';
  const elastic = r.envelope?.length && st.lathUtil?.length;
  if (!elastic || mode === 'off') { S.viewer.colorCurves(null, null, null); showUtilLegend(false); return; }
  const u = mode === 'envelope' ? r.envelope : st.lathUtil, na = st.a.length;
  S.viewer.colorCurves(u.slice(0, na).map(utilizationColor), u.slice(na).map(utilizationColor), null);
  kinLegend(st);
}

function kinLegend(st) {
  const mode = S.kinColour || 'state';
  if (mode === 'off' || !S.kin.envelope?.length || !st.lathUtil?.length) return;
  showUtilLegend(true, mode === 'envelope' ? 'strain envelope over the whole motion · 1 = limit' : `strain utilization at fold ${st.fold.toFixed(2)} · peak ${fmt(st.utilization, 2)} · 1 = limit`);
}

function showKinState(k) {
  const r = S.kin; if (!r) return;
  k = Math.max(0, Math.min(r.states.length - 1, k));
  const st = r.states[k];
  S.kinShown = S.kinAt = k;
  applyOpacity(); showFold(k, st.fold);
  S.viewer.setCurves(st.a, st.b); hideFamilies();
  colourKinLaths(st);
  showKinText(k);
}

/** The figures of state k, in the metres of the span the motion was solved for. */
function showKinText(k) {
  const r = S.kin, st = r.states[k];
  $('kfold').nextElementSibling.value = st.fold.toFixed(2);
  const m = r.metres, na = st.a.length;
  let env = '';
  if (r.envelope?.length) {
    const n = r.envelope.length, over = (st.lathUtil || []).filter((u) => u > 1).length;
    const w = r.worstLath, ws = r.states[r.worstState];
    env = `\nthrough the motion: <b class="${r.buildableLaths === n ? 'ok' : 'bad'}">${r.buildableLaths} / ${n}</b> laths stay within the strain limit` +
      (w >= 0 ? ` · worst <b>${kinLathName(w, na)}</b> <b class="${r.envelope[w] <= 1 ? 'ok' : 'bad'}">${fmt(r.envelope[w], 2)}</b> at fold ${ws.fold.toFixed(2)} (${KIN_SOURCE[r.envelopeSource[w]] || '—'})` : '') +
      ` · over the limit in this state: <b class="${over ? 'bad' : 'ok'}">${over}</b>` +
      (st.utilization > 0 ? ` · energy <b>${fmt(st.bending, 1)}</b> J bending + <b>${fmt(st.twist, 1)}</b> J twist` : '');
  }
  let deploy = '';
  if (r.designA?.length) {
    // the deployment from the flat kit: how far the deployed shape is from the design, in joint spacings, and the table
    const okShape = st.shapeRms <= 0.1;
    deploy = `\nflat kit pressed in <b>${r.pressMs} ms</b> (joint drift <b>${r.pressDrift.toExponential(1)}</b>, ${fmt(r.pressHeight * m * 1000, 1)} mm off the plane) · kicked <b>${fmt(r.kickApplied, 2)}</b> × spacing along the softest mode (stiffness ${r.modeStiffness.toExponential(1)})` +
      ` · <b>${r.scissors}</b> scissors opened to <b>${fmt(r.targetMin, 0)}° … ${fmt(r.targetMax, 0)}°</b>\n` +
      `shape against the design: rms <b class="${okShape ? 'ok' : 'bad'}">${fmt(st.shapeRms, 3)}</b> × spacing (largest ${fmt(st.shapeMax, 2)}; nodes ${fmt(st.alignRms, 3)} after alignment${r.mirrored ? ', the mirror branch' : ''})` +
      ` · rise <b>${fmt(st.height * m, 2)} m</b> of <b>${fmt(r.designRise * m, 2)} m</b> · <b>${st.contacts}</b> lath ends on the table · scissors within <b>${fmt(st.scissorMiss, 1)}°</b> of their targets`;
  }
  $('kin-stats').innerHTML = `${r.nodes} nodes · ${r.joints} joints · ${r.laths} laths · ${r.drivers} driven · ${r.ms} ms\n` +
    `fold <b>${st.fold.toFixed(2)}</b> · height <b>${fmt(st.height * m, 2)} m</b> · span <b>${fmt(st.span * m, 2)} m</b> · crossing <b>${fmt(st.minAngle, 0)}° … ${fmt(st.maxAngle, 0)}°</b>\n` +
    `joint drift <b>${st.drift.toExponential(1)}</b> · off asymptotic <b>${fmt(st.asymptotic, 2)}°</b> · driver miss <b>${fmt(st.miss * m * 1000, 0)} mm</b>` + deploy +
    (st.utilization > 0 ? ` · strain utilization <b class="${st.utilization <= 1 ? 'ok' : 'bad'}">${fmt(st.utilization, 2)}</b>` : '') + (r.natural === k ? ' · <b>natural state</b> (least energy)' : '') + (st.converged ? '' : ' · <span class="bad">not converged</span>') + env;
}

/**
 * Along the fold: peak strain utilization on an absolute scale with the limit drawn at 1, and the strain energy
 * Π = bending + twist as stacked areas on one energy scale (Schikore et al. 2020's energy diagram; Wan et al. 2025
 * report the same split per stage). Without a section (no elastic reading) it falls back to the geometry:
 * height and smallest crossing angle, each on its own range.
 */
function drawKinPlot() {
  const r = S.kin, c = $('kin-plot'); if (!r) return;
  const dpr = Math.min(2, window.devicePixelRatio || 1);
  const w = c.clientWidth, h = c.clientHeight;
  c.width = Math.round(w * dpr); c.height = Math.round(h * dpr);
  const ctx = c.getContext('2d'); ctx.setTransform(dpr, 0, 0, dpr, 0, 0); ctx.clearRect(0, 0, w, h);
  const css = (n) => getComputedStyle(document.documentElement).getPropertyValue(n).trim();
  const n = r.states.length, X = (i) => 8 + (i / Math.max(1, n - 1)) * (w - 16);
  const top = 14, bottom = h - 6, Y = (t) => bottom - t * (bottom - top);
  ctx.font = `10px ${getComputedStyle(document.body).fontFamily}`;
  const elastic = r.states.some((s) => s.utilization > 0);
  S.kinPlot = { elastic };
  if (elastic) {
    // energy areas: bending from 0, twist stacked on top, one scale (0 … max Π)
    const eMax = Math.max(1e-30, ...r.states.map((s) => s.bending + s.twist));
    const area = (lo, hi, col) => {
      ctx.fillStyle = col; ctx.globalAlpha = 0.22; ctx.beginPath();
      r.states.forEach((s, i) => { const y = Y(hi(s) / eMax); if (i) ctx.lineTo(X(i), y); else ctx.moveTo(X(i), y); });
      for (let i = n - 1; i >= 0; i--) ctx.lineTo(X(i), Y(lo(r.states[i]) / eMax));
      ctx.closePath(); ctx.fill(); ctx.globalAlpha = 1;
    };
    area(() => 0, (s) => s.bending, css('--famA'));
    area((s) => s.bending, (s) => s.bending + s.twist, css('--famB'));
    // utilization on an absolute scale: 0 … max(1.2, peak), limit at 1
    const uMax = Math.max(1.2, ...r.states.map((s) => s.utilization)) * 1.05;
    ctx.strokeStyle = css('--muted'); ctx.setLineDash([4, 3]); ctx.lineWidth = 1; ctx.beginPath(); ctx.moveTo(8, Y(1 / uMax)); ctx.lineTo(w - 8, Y(1 / uMax)); ctx.stroke(); ctx.setLineDash([]);
    ctx.strokeStyle = css('--ink'); ctx.lineWidth = 1.8; ctx.beginPath();
    r.states.forEach((s, i) => { const y = Y(s.utilization / uMax); if (i) ctx.lineTo(X(i), y); else ctx.moveTo(X(i), y); });
    ctx.stroke();
    if (r.natural >= 0) { const s = r.states[r.natural]; ctx.fillStyle = css('--ink'); ctx.beginPath(); ctx.arc(X(r.natural), Y((s.bending + s.twist) / eMax), 3.2, 0, 2 * Math.PI); ctx.fill(); }
    ctx.fillStyle = css('--muted'); ctx.textBaseline = 'top';
    ctx.textAlign = 'left'; ctx.fillText(`utilization 0 … ${fmt(uMax, 2)} · limit 1`, 8, 1);
    const eMin = Math.min(...r.states.map((s) => s.bending + s.twist));
    ctx.textAlign = 'right'; ctx.fillText(`Π ${fmt(eMin, 1)} … ${fmt(eMax, 1)} J (axis from 0)`, w - 8, 1);
    S.kinPlot = { elastic, uMax, eMax, limitY: Y(1 / uMax) };
  } else {
    const series = [[r.states.map((s) => s.height), css('--ink')], [r.states.map((s) => s.minAngle), css('--famA')]];
    for (const [vals, col] of series) {
      const lo = Math.min(...vals), hi = Math.max(...vals), span = Math.max(1e-12, hi - lo);
      ctx.strokeStyle = col; ctx.lineWidth = 1.8; ctx.beginPath();
      vals.forEach((v, i) => { const y = Y((v - lo) / span); if (i) ctx.lineTo(X(i), y); else ctx.moveTo(X(i), y); });
      ctx.stroke();
    }
  }
  $('kin-caption').textContent = elastic
    ? 'along the fold — line: peak strain utilization (dashed: the limit 1); shaded: strain energy Π split into bending (A colour) and twist (B colour) on one scale; dot: natural state (least Π)'
    : 'along the fold: height (ink) and smallest crossing angle (A colour), each on its own range — give the laths a section for the strain reading';
  const k = +$('kfold').value;
  ctx.strokeStyle = css('--muted'); ctx.setLineDash([3, 2]); ctx.beginPath(); ctx.moveTo(X(k), top); ctx.lineTo(X(k), h); ctx.stroke(); ctx.setLineDash([]);
}

// ---------------------------------------------------------------------------
// Pieces: stock lengths, splices, joints and boards
// ---------------------------------------------------------------------------

function piecesOptions() {
  const o = lathOpts();
  return { stock: +$('pstock').value / toMetres(), margin: mmToModel(+$('pmargin').value), splice: mmToModel(+$('psplice').value), kerf: mmToModel(+$('pkerf').value),
    balance: $('pbalance').checked, width: o.width, thickness: o.thickness, upright: o.upright, align: o.align, shape: o.section,
    notches: $('pnotches').checked, lap: 0.5, clearance: 0 };
}

async function runPieces(live) {
  if (!S.netData) { $('pieces-stats').textContent = 'Trace a net first.'; $('pieces-result').classList.remove('hidden'); return; }
  const opts = piecesOptions();
  await withBusy('cutting the laths…', async () => {
    const r = await solve('pieces', opts);
    if (!r) return;
    $('pieces-result').classList.remove('hidden');
    S.pieces = r.error ? null : r;
    if (r.error) { $('pieces-stats').innerHTML = `<span class="bad">${r.error}</span>`; showResult(S.show); return; }
    showResult(live === true ? S.show : 'pieces');
    const m = toMetres(), mm = (x) => fmt(x * m * 1000, 0);
    const stockM = +$('pstock').value;
    const bound = r.boards > r.lowerBound ? `at least <b>${r.lowerBound}</b> needed — first-fit decreasing is within 11/9 of the optimum` : 'the lower bound: no packing does better';
    $('pieces-stats').innerHTML = `<b>${r.laths}</b> laths → <b>${r.pieces}</b> pieces · <b>${r.splices}</b> splices · pieces <b>${fmt(r.shortestPiece * m, 2)} … ${fmt(r.longestPiece * m, 2)} m</b> · <b>${fmt(r.totalLength * m, 1)} m</b> of lath · ${r.ms} ms\n` +
      `joints <b>${r.joints}</b>` + (r.minClearance >= 0 ? ` · nearest cut to a joint <b>${mm(r.minClearance)} mm</b> (margin ${$('pmargin').value})` : '') +
      (r.splices ? ` · splice <b>${$('psplice').value} mm</b> half-lap` : '') + '\n' +
      `<b>${r.boards}</b> boards of ${stockM} m (${bound}) · material <b class="${r.material >= 0.9 ? 'ok' : ''}">${(100 * r.material).toFixed(1)} %</b> · offcuts <b>${fmt(r.waste * m, 1)} m</b>` +
      (r.tooLong ? ` · <span class="bad">${r.tooLong} pieces longer than the stock (shorten the splice)</span>` : '') +
      (opts.notches ? `\n${r.lapNotches} lap notches at the crossings · ${r.spliceNotches} splice notches` + (r.mixedCrossings ? ` · ${r.mixedCrossings} flat × upright crossings have no lap notch (the G slats rest on the A / B laths)` : '') : '');
    $('pieces-boards-txt').textContent = `${r.boards} × ${stockM} m · ${(100 * r.material).toFixed(0)} % used`;
    drawBoards(r);
    $('pieces-legend').innerHTML = `<div><i style="background:var(--famA)"></i><i style="background:var(--famA);opacity:.45"></i><b>pieces</b> — consecutive pieces of a lath alternate full and pale in the family colour; <i style="background:var(--ink)"></i><b>cuts</b> — where two pieces meet, lapping over the splice length</div>` +
      (opts.notches ? `<div><i style="background:var(--warn)"></i><b>notches</b> — the half-lap solids Net Joints and Lath Segment subtract from the swept laths</div>` : '');
    updateRecipe();
  });
}

function drawPieces() {
  const r = S.pieces, v = S.viewer; if (!r) return;
  const css = (n) => getComputedStyle(document.documentElement).getPropertyValue(n).trim();
  const fam = ['A', 'B', 'G'], col = [css('--famA'), css('--famB'), css('--famG')];
  // pieces replace the lath curves: full colour and a pale shade alternate along each lath
  for (let f = 0; f < 3; f++) {
    for (let parity = 0; parity < 2; parity++) {
      const curves = [];
      for (let i = 0; i < r.piecePolylines.length; i++) if (r.pieceFamily[i] === f && (r.pieceOrdinal[i] & 1) === parity) curves.push(r.piecePolylines[i]);
      const c = new THREE_COLOR(col[f]); if (parity) c.lerp(new THREE_COLOR(v.hex('paper')), 0.55);
      v.showPolylines(`piece${fam[f]}${parity}`, curves, c.getHex(), 2.4);
    }
    v.setFamilyVisible(fam[f], false);
  }
  for (const [f, id] of [['A', 'famA'], ['B', 'famB'], ['G', 'famG']]) { v.setOverlayVisible(`piece${f}0`, $(id).checked); v.setOverlayVisible(`piece${f}1`, $(id).checked); }
  v.showPoints('cuts', r.cutPoints, 'ink', 6);
  if (r.notchVertices.length) v.showSolid('notches', r.notchVertices, r.notchFaces, 'warn'); else v.clearOverlay('notches');
}

function drawBoards(r) {
  const c = $('pieces-boards'); if (!c) return;
  const dpr = Math.min(2, window.devicePixelRatio || 1);
  const w = c.clientWidth, h = c.clientHeight;
  c.width = Math.round(w * dpr); c.height = Math.round(h * dpr);
  const ctx = c.getContext('2d'); ctx.setTransform(dpr, 0, 0, dpr, 0, 0); ctx.clearRect(0, 0, w, h);
  const css = (n) => getComputedStyle(document.documentElement).getPropertyValue(n).trim();
  const col = [css('--famA'), css('--famB'), css('--famG')];
  const stock = piecesOptions().stock, kerf = piecesOptions().kerf;
  const n = r.boardPieces.length; if (!n) return;
  const maxRows = 24, rows = Math.min(n, maxRows), foot = n > rows ? 14 : 0, rh = (h - 4 - foot) / rows, gap = Math.min(2, rh * 0.25);
  const X = (len) => 2 + (len / stock) * (w - 4);
  for (let b = 0; b < rows; b++) {
    const y = 2 + b * rh;
    ctx.fillStyle = css('--surface2') || '#eee'; ctx.fillRect(2, y, w - 4, rh - gap);
    let at = 0;
    r.boardPieces[b].forEach((i, k) => {
      if (k > 0) { ctx.fillStyle = css('--ink'); ctx.fillRect(X(at), y, Math.max(1, X(at + kerf) - X(at)), rh - gap); at += kerf; }
      ctx.fillStyle = col[r.pieceFamily[i]]; ctx.globalAlpha = (r.pieceOrdinal[i] & 1) ? 0.55 : 1;
      ctx.fillRect(X(at), y, Math.max(1, X(at + r.pieceLengths[i]) - X(at)), rh - gap); ctx.globalAlpha = 1;
      at += r.pieceLengths[i];
    });
  }
  if (n > rows) { ctx.fillStyle = css('--muted'); ctx.font = '11px system-ui, sans-serif'; ctx.textAlign = 'right'; ctx.fillText(`+ ${n - rows} more boards`, w - 6, h - 4); }
}

// ---------------------------------------------------------------------------
// Kit: the flat assembly, the strips and the deployment
// ---------------------------------------------------------------------------

const svgUrl = (svg) => 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg);

function kitOptions() {
  const o = lathOpts();
  const scale = +$('kscale').value, toMm = toMetres() * 1000 / scale;
  // 1 : 1 — the Laths section; a model — its own strip and sheet, in mm of the model
  const width = scale === 1 ? o.width : +$('kwidth').value / toMm, thickness = scale === 1 ? o.thickness : +$('kthick').value / toMm;
  return { width, thickness, upright: o.upright, joint: +$('kjoint').value, hole: 0, clearance: +$('kclear').value / toMm,
    toMm, sheetWidth: +$('ksheetw').value, sheetHeight: +$('ksheeth').value, stiffness: 0.3, steps: 8, splice: $('ksplit').checked ? 0 : -1, hub: +$('khub').value, hubRadius: 0 };
}

async function runKit() {
  if (!S.netData || S.net !== 'asymptotic') { $('kit-stats').textContent = 'The kit needs an asymptotic net (two families): pick Asymptotic in the Net block.'; $('kit-result').classList.remove('hidden'); return; }
  const opts = kitOptions(), scale = +$('kscale').value, { width, thickness } = opts;
  await withBusy('pressing the net flat and cutting the strips…', async () => {
    const r = await solve('kit', opts);
    if (!r) return;
    $('kit-result').classList.remove('hidden');
    S.kit = r.error ? null : r;
    if (r.error) { $('kit-stats').innerHTML = `<span class="bad">${r.error}</span>`; $('kitzip').classList.add('hidden'); return; }
    const mm = opts.toMm;
    $('kit-stats').innerHTML = `1 : ${scale} · <b>${r.strips}</b> strips · <b>${r.joints}</b> joints${r.hubs ? ` (${r.hubs} hub)` : ''} · <b>${fmt(r.totalLength * mm / 1000, 1)} m</b> of ${fmt(width * mm, 1)} × ${fmt(thickness * mm, 1)} mm · longest <b>${fmt(r.longestStrip * mm, 0)} mm</b>\n` +
      `<b>${r.sheets}</b> sheet${r.sheets === 1 ? '' : 's'} of ${opts.sheetWidth} × ${opts.sheetHeight} mm · material used <b>${(r.utilisation * 100).toFixed(0)} %</b>` + (r.sheets > r.areaBound ? ` (area bound ${r.areaBound})` : '') +
      (r.diagonal ? ` · <b>${r.diagonal}</b> long strip${r.diagonal === 1 ? '' : 's'} on the diagonal` : '') +
      (r.split ? ` · <b>${r.split}</b> long strip${r.split === 1 ? '' : 's'} split into ${r.pieces} pieces, lap ${r.spliceMin < r.splice - 0.5 ? `${r.spliceMin.toFixed(0)}–${r.splice.toFixed(0)}` : r.splice.toFixed(0)} mm` : '') +
      (r.lapClashes ? ` · <span class="bad">${r.lapClashes} laps reach a joint</span>` : '') +
      (r.tooLong ? ` + <span class="bad">${r.tooLong} strips longer than the sheet (own drawing)</span>` : '') +
      (r.slotMax > 0 ? ` · slots <b>${fmt(r.slotMin * mm, 1)}–${fmt(r.slotMax * mm, 1)} mm</b> (joints down to ${fmt(r.minAngle, 0)}°)` : '') +
      (r.plates ? ` · hub plate${r.plates > 1 ? 's' : ''} <b>Ø ${fmt(r.plateDiameter * mm, 0)} mm</b>, rays move ${fmt(r.plateAngleDrift, 3)}° while deploying${r.plateCramped ? ' <span class="bad">(cramped: raise the spacing or narrow the strips)</span>' : ''}` : '') +
      (r.platelessHubs ? ` · <span class="bad">${r.platelessHubs} hub${r.platelessHubs > 1 ? 's' : ''} with a lath passing through: pin hole kept</span>` : '') +
      `\nflat to <b>${fmt(r.flatness * mm, 2)} mm</b> · joint spacing kept to <b>${(r.drift * 100).toFixed(2)} %</b> · ${r.ms} ms`;
    $('kit-assembly').src = svgUrl(r.assemblySvg);
    $('kit-deploy').src = svgUrl(r.deploymentSvg);
    $('kit-sheet').src = svgUrl(r.firstSheetSvg);
    $('kitzip').classList.remove('hidden'); markOld();
  });
}

function downloadKit() {
  const r = S.kit; if (!r?.zip) return;
  const bin = atob(r.zip), bytes = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
  const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob([bytes], { type: 'application/zip' }));
  a.download = `mite-kit-${S.shape}.zip`;
  document.body.appendChild(a); a.click(); a.remove();
  setTimeout(() => URL.revokeObjectURL(a.href), 5000);
}

// ---------------------------------------------------------------------------
// Recipe
// ---------------------------------------------------------------------------

function updateRecipe() {
  const lines = ['Mite for Grasshopper — reproduce this view', `mesh: ${SHAPES[S.shape].name} (${SHAPES[S.shape].formula.join(' ')})` + (S.shape !== 'loft' && S.shape !== 'file' ? ` (${SHAPES[S.shape].params.map((p, i) => `${p[0]} = ${S.params[i]}`).join(', ')})` : '')];
  if (S.mode !== 'shaded' && S.mode !== 'zebra') {
    const comp = { K: 'Gaussian Curvature → K', H: 'Mean Curvature → H', k1: 'Principal Curvature → K1', k2: 'Principal Curvature → K2', radius: 'Principal Curvature → K1, K2 (1/max)', anticlastic: 'Asymptotic Net → Anticlastic (K)' }[S.mode];
    lines.push(`analysis: ${comp} → Mesh Colour Map (Radius = ${S.smooth})`);
  }
  if (S.net !== 'none') {
    const o = netOptions();
    const comp = { asymptotic: 'Asymptotic Net', conjugate: 'Conjugate Net', geodesic: 'Geodesic Net', geodesicBoth: 'Geodesic Net ×2', streamMax: 'Curvature Streamlines (MaxDir = True)', streamMin: 'Curvature Streamlines (MaxDir = False)', chebyshev: 'Chebyshev Net', isocurves: 'Mesh Isocurves' }[S.net];
    let p = `${comp}: `;
    if (S.net === 'chebyshev') p += `L = ${fmt(o.edgeLength)}, Count = ${o.count}, Angle = ${o.angleDeg}° → Angles (colour by |An − 90|, lock at ${$('lockangle').value}°), Curvature (Kc, Hazzidakis per cell)`;
    else if (S.net === 'isocurves') p += `field ${o.field}, ${o.levels} levels → Curves (one branch per level: Text Tag the branch's level)`;
    else if (o.layout === 3) p = `Asymptotic Web: Spacing = ${fmt(o.spacing)}, Symmetry = ${o.symmetry} (−1 detect), Seed = ${S.seed >= 0 ? S.seed : 'auto'}` + (S.aag ? ' → AAG Web (Iterations 16, Proximity 0.3)' : $('diagonals').checked ? ' → Diagonals (G)' : '');
    else if (o.layout === 4) p += `AutoSpace = True, Spacing = ${fmt(o.spacing)}, Guide = the horizontal section through the seed (nodes every Spacing along it; any curve pulled to the mesh works in Grasshopper), Step = 0 (auto)`;
    else p += `AutoSpace = True, Spacing = ${fmt(o.spacing)}, Layout = ${o.layout} (${["evenly spaced fill", "web from the border", "web from the seed cross"][o.layout]}), Continuous = ${o.continuous}, Step = 0 (auto)`;
    if (S.net === 'asymptotic' && o.layout !== 3) p += `, MinAngle = ${o.minAngle}`;
    if (S.seed >= 0) p += `, Seed = ${S.seed}`;
    if (directionRelevant()) p += `, Direction = (${o.direction.map((x) => x.toFixed(2)).join(', ')})`;
    if ((S.net === 'geodesic' || S.net === 'geodesicBoth') && o.fromBorder) p += `, FromBorder = True, BorderAngle = ${o.borderAngle}`;
    lines.push(p);
  }
  if (S.panels && !S.panels.error) lines.push(`Net Topology (A, B from the net) → Mesh, Planarity, Deviation${S.panels.planarized ? ` → Planarize Mesh (Iterations = 300${$('panels-fixborder').checked ? ', Fixed = the border nodes' : ''})` : ''}`);
  if (S.lathUtil || S.lath) {
    const o = lathOpts();
    lines.push(`every lath (model units, span ${$('span').value} m): Lath Analysis / Lath Sweep: Width = ${fmt(o.width, 4)} (${$('width').value} mm), Thickness = ${fmt(o.thickness, 4)} (${$('thick').value} mm), Upright = ${o.upright} (G flat), MaxStrain = ${o.maxStrain}, Shape = ${o.section}`);
    lines.push('Lath Unroll: same Width / Upright → Patterns');
  }
  if (S.frame && !S.frame.error) {
    const f = frameOptions();
    lines.push(`Gridshell Analysis: Supports = ${f.supports === 'border' ? 'lath ends on the border' : f.supports === 'lowest' ? `lath ends in the lowest ${$('band').value} %` : `${S.picked.length} picked points`}, SupportType = ${f.supportType}, JointStiffness = ${f.jointStiffness < 0 ? -1 : f.jointStiffness} N·m/rad, Density = ${f.density}, AreaLoad = ${f.areaLoad} N/m², Load = (0,0,−${f.lineLoad}) N/m`);
  }
  if (S.pieces && !S.pieces.error) { const o = piecesOptions(); lines.push(`Net Joints: A, B (W, T, Upright as the laths) → Points, Angles, NotchesA / NotchesB; Lath Segment: Curves = A + B (+ G), Joints = Net Joints Points, StockLength = ${fmt(o.stock, 3)} (${$('pstock').value} m), Margin = ${fmt(o.margin, 4)}, SpliceLength = ${fmt(o.splice, 4)}, Balance = ${o.balance}, Kerf = ${fmt(o.kerf, 4)} → Segments, Cuts, Ne / Ns, Board, Boards, Material, Report`); }
  if (S.kit) lines.push(`Flat Kit: A, B from the net, P = the seed, scale 1 : ${$('kscale').value} (W, T in model units), Upright = ${$('upright').checked}, Joint = ${$('kjoint').value}, HubPlates = ${$('khub').value}, SheetWidth = ${$('ksheetw').value}, SheetHeight = ${$('ksheeth').value}, Splice = ${$('ksplit').checked ? 0 : -1} → Folder + Write for the SVG / DXF / CSV`);
  if (S.kin) lines.push(`Net Kinetics: drive ${S.drive}, amplitude ${$('kamp').value}, Stiffness = ${$('kstiff').value}, Steps = ${$('ksteps').value}`);
  if (S.shape !== 'file') lines.push(`lengths are in the units of the test shape; the files saved here are in metres, ${fmt(toMetres(), 4)} × as large`);
  $('recipe').textContent = lines.join('\n');
}

// ---------------------------------------------------------------------------
// Export: what the model shows, at the size of the real span
// ---------------------------------------------------------------------------

/** Metres per unit of a 3D file; the visitor's own mesh keeps its units, so the curves land on the model they came from. */
const fileScale = () => S.shape === 'file' ? 1 : toMetres();

/** The curves on the model by family: the net (with G, or optimised), its pieces, or the motion at the chosen fold. Hidden families stay out. */
function shownCurves() {
  let of = currentFamilies();
  if (S.show === 'motion') { const st = S.kin.states[S.kinShown]; of = { a: st.a, b: st.b, g: [] }; }
  if (S.show === 'pieces') { of = { a: [], b: [], g: [] }; S.pieces.piecePolylines.forEach((c, i) => of['abg'[S.pieces.pieceFamily[i]]].push(c)); }
  return [['A', of.a, 5], ['B', of.b, 1], ['G', of.g, 3]].filter(([f, c]) => c.length && $('fam' + f).checked).map(([name, curves, aci]) => ({ name, curves, aci }));
}

const fileName = (what, type) => `mite-${S.shape}-${S.net === 'none' ? '' : S.net + '-'}${what}.${type}`;
const shownName = () => S.show === 'motion' ? `fold-${S.kin.states[S.kinShown].fold.toFixed(2)}` : S.show === 'pieces' ? 'pieces' : 'curves';

/** The cutting pattern of the selected lath, or of every lath of the net. */
async function downloadPatterns() {
  const f = currentFamilies(), o = lathOpts(), m = toMetres(), era = S.era, gen = S.gen, sel = S.selected;
  const which = sel ? [[sel.family, sel.index, f[sel.family.toLowerCase()][sel.index]]] : ['A', 'B', 'G'].flatMap((n) => f[n.toLowerCase()].map((c, i) => [n, i, c]));
  await withBusy('unrolling the laths…', async () => {
    const laths = [];
    for (const [family, i, pts] of which) {
      const L = await K('lath', pts.flat(), o.width, o.thickness, family !== 'G' && o.upright, o.maxStrain, false, o.section);
      if (gen !== S.gen || era !== S.era) return;
      const marks = await marksFor(family, i, pts, L, o);
      if (gen !== S.gen || era !== S.era) return;
      if (L.unrollA?.length) laths.push({ ...L, marks, id: family + i, name: `${family} #${i} · ${fmt(L.flatLength * m * 1000, 0)} mm${family !== 'G' && o.upright ? '' : ' · outer face'}` });
      working((laths.length + 1) / which.length);
    }
    if (!laths.length) { say('These laths do not unroll'); return; }
    if (laths.length < which.length) say(`${which.length - laths.length} laths do not unroll and are left out`);
    save.text(fileName(sel ? `pattern-${sel.family}${sel.index}` : 'patterns', 'svg'), patternsToSVG(laths, m * 1000, +$('width').value), 'image/svg+xml');
  });
}

/** One colour bar as it stands under the model. */
function barOf(id) {
  const box = $(id), i = box.querySelector('i'), [lo, hi] = [...box.children].filter((e) => e.tagName === 'SPAN').map((e) => e.textContent);
  return { lo, hi, title: [...box.querySelectorAll('b')].map((b) => [...b.childNodes].filter((n) => !n.classList?.contains('hidden')).map((n) => n.textContent).join('')).join(''),
    stops: [...i.style.background.matchAll(/(rgb\([^)]+\))\s+([\d.]+)%/g)].map((x) => [+x[2] / 100, x[1]]),
    ticks: [...i.querySelectorAll('em')].map((e) => [parseFloat(e.style.left) / 100, e.textContent]) };
}

/** What the model is, in one line: under the picture, and for those who cannot see it. */
function modelCaption() {
  const laths = S.netData ? ` · ${$('nets').querySelector('.on').textContent.toLowerCase()} · ${S.netData.countA + S.netData.countB} laths of ${$('width').value} × ${$('thick').value} mm` : '';
  const shown = S.show === 'motion' ? ` · fold ${S.kin.states[S.kinShown].fold.toFixed(2)}` : S.show === 'net' ? '' : ` · ${S.show}`;
  return `${SHAPES[S.shape].name}${laths} · span ${$('span').value} m${shown}`;
}

/** Names the model for a screen reader and, when that changes, says it once. */
function describeModel() {
  if (!S.stats) return;
  const colours = ['legend', 'ulegend', 'clegend'].filter((id) => !$(id).classList.contains('hidden')).map((id) => barOf(id).title);
  const text = [modelCaption(), ...colours].join(' · ');
  if ($('model-says').textContent === text) return;
  $('model-says').textContent = text; $('gl').setAttribute('aria-label', `3D model: ${text}`);
}

async function downloadPicture() {
  if (S.kinTimer) settleMotion(S.kinShown); // the picture names the fold it shows
  const css = getComputedStyle(document.documentElement), col = (n) => css.getPropertyValue(n).trim();
  S.viewer.setOverlayVisible('seed', false); // a handle, not part of the design
  const { url, scale } = S.viewer.screenshot();
  S.viewer.setOverlayVisible('seed', true);
  save.png(fileName(S.show === 'motion' ? shownName() : S.show, 'png'), await pictureWithLegend(url, { scale, paper: col('--bg'), ink: col('--ink'), muted: col('--muted-text'), font: getComputedStyle(document.body).fontFamily,
    caption: modelCaption(), bars: ['legend', 'ulegend', 'clegend'].filter((id) => !$(id).classList.contains('hidden')).map(barOf) }));
}

/** An export button is live only when there is something to save, and says what is missing; the line under them says what is saved. */
function updateExports() {
  const set = (id, ok, missing, what = '') => { const b = $(id); b.disabled = !ok; b.title = ok ? what : missing; };
  const sel = S.selected, laths = S.net !== 'isocurves';
  set('dl-mesh', !!S.vertices, 'No surface yet');
  for (const id of ['dl-curves', 'dl-dxf']) set(id, !!S.netData && shownCurves().length > 0, 'Choose a net first');
  set('dl-pattern', !!S.netData && laths, laths ? 'Choose a net first' : 'Isocurves are not laths', 'Grasshopper: Lath Unroll');
  $('dl-pattern').textContent = sel ? `pattern of ${sel.family} #${sel.index} .svg` : 'all patterns .svg';
  const showing = { net: S.netData ? 'the net' : 'the surface', pieces: 'the pieces', structure: 'the net', motion: 'the motion at this fold' }[S.show];
  $('export-note').textContent = `Curves and picture save what the model shows: ${showing}. ` +
    (S.shape === 'file' ? '3D files keep the units of your mesh' : `3D files are in metres, at the span of ${$('span').value} m`) +
    `; patterns are 1 : 1 in millimetres, ${sel ? 'of the selected lath' : 'every lath on one sheet, or select one'}, with a line and a name where another lath crosses.`;
}

// ---------------------------------------------------------------------------
// The design in the page address (design.js): share, reload, examples
// ---------------------------------------------------------------------------

/** Has the visitor turned the view away from the fitted one? */
function viewMoved() {
  if (!S.cameraHome) return false;
  return S.viewer.getCamera().some((x, i) => Math.abs(x - S.cameraHome[i]) > 0.01 * S.size);
}

/** The design as address text, with the view unless `view` is false; null on the visitor's own mesh, which cannot travel in an address. */
function designText({ view = true } = {}) {
  if (S.shape === 'file' && view) return null;
  const defaults = SHAPES[S.shape].params.map((p) => p[3]);
  return encodeDesign({
    shape: S.shape, params: defaults.map((v, i) => S.params[i] ?? v), defaults, mode: S.mode, net: S.net, layout: S.layout,
    seed: S.seed, dir: directionRelevant() && S.dir.join() !== DEFAULT_DIR.join() ? S.dir : null,
    loft: S.shape === 'loft' && S.loft?.edited ? S.loft.flatControls().flat() : null,
    camera: view && viewMoved() ? S.viewer.getCamera() : null, upright: $('upright').checked,
  }, $);
}

let rememberTimer = null;
/** Writes the design into the address once the user pauses; no history entry, so Back still leaves the page. */
function remember() {
  clearTimeout(rememberTimer);
  S.addressDue = true; // until it is written: the smoke test waits for it
  rememberTimer = setTimeout(() => {
    if (S.busy > 0 || S.loading) { remember(); return; }
    S.addressDue = false;
    const text = designText(); // null on the visitor's own mesh: no address, and no example is the active one
    history.replaceState(null, '', text ? '#' + text : location.pathname + location.search);
    markExample(text);
    S.history.settle(designStep()); showSteps();
  }, 400);
}

// ---------------------------------------------------------------------------
// Undo and redo (history.js) over the same text
// ---------------------------------------------------------------------------

function designStep() {
  return { text: designText({ view: false }), file: S.shape === 'file' ? S.file : null, picked: $('supports').value === 'picked' ? S.picked.slice() : null };
}

/** Notes a change of the design as a step; `e` is the event that made it. A change of the view alone is not a step. */
function record(e) {
  const t = e?.target;
  S.history.push(designStep(), t?.type === 'range' ? t : null);
  showSteps();
}

/** A control's name as the panel writes it, without its unit. */
function controlName(id) {
  const l = document.querySelector(`label[for="${id}"]`) || $(id)?.closest('label');
  const text = l && [...l.childNodes].filter((n) => n.nodeType === Node.TEXT_NODE).map((n) => n.textContent.trim()).join(' ').trim();
  return text || id;
}

const MAC = /Mac|iPhone|iPad/.test(navigator.platform);
function showSteps() {
  const h = S.history;
  for (const [id, by, can, keys] of [['undo', -1, h.canUndo, MAC ? '⌘Z' : 'Ctrl+Z'], ['redo', 1, h.canRedo, MAC ? '⇧⌘Z' : 'Ctrl+Shift+Z']]) {
    const word = id === 'undo' ? 'Undo' : 'Redo', what = h.label(by, controlName);
    $(id).disabled = !can;
    $(id).title = can ? `${word}: ${what} (${keys})` : `Nothing to ${id}`;
    $(id).setAttribute('aria-label', can ? `${word}: ${what}` : word);
  }
}

let saidTimer = null;
function say(text) {
  $('said').textContent = text; $('said').classList.add('on');
  clearTimeout(saidTimer); saidTimer = setTimeout(() => $('said').classList.remove('on'), 2200);
}

async function step(by) {
  const what = S.history.label(by, controlName), to = S.history.move(by);
  if (!to) return;
  say(`${by < 0 ? 'Undone' : 'Redone'}: ${what}`);
  if (to.file) S.file = to.file;
  setDesign(to.text, true);
  if (to.picked) { $('supports').value = 'picked'; $('supports').dispatchEvent(new Event('change')); }
  showSteps(); markExample(designText());
  await loadShape();
  if (S.history.current !== to) return; // another step was taken meanwhile
  hideFamilies();
  if (to.picked) { S.picked = to.picked.slice(); showPicked(); }
  remember();
}

function markExample(text) {
  document.querySelectorAll('#examples button').forEach((b, i) => {
    const on = EXAMPLES[i].hash === text;
    b.classList.toggle('on', on); b.setAttribute('aria-pressed', on ? 'true' : 'false');
  });
}

/** Puts a design (address text) into the controls; the caller loads the shape. `own` lets the visitor's own mesh through (undo). */
function setDesign(text, own = false) {
  const values = (box, key) => [...$(box).querySelectorAll('button')].map((b) => b.dataset[key]);
  const d = decodeDesign(text, { shapes: SHAPES, modes: values('modes', 'mode'), nets: values('nets', 'net'), layouts: values('layouts', 'layout'), own });
  S.shape = d.shape; renderShapeParams();
  $('shape-params').querySelectorAll('input').forEach((inp, i) => { inp.value = d.params[i]; S.params[i] = +inp.value; inp.nextElementSibling.value = inp.value; });
  for (const id of CONTROLS) setControl($(id), d.controls[id]);
  $('upright').checked = d.upright;
  S.res = +$('res').value; S.smooth = +$('smooth').value;
  S.mode = d.mode; S.net = d.net; S.layout = d.layout; S.seed = d.seed; S.dir = d.dir || DEFAULT_DIR.slice();
  $('modes').querySelectorAll('button').forEach((b) => b.classList.toggle('on', b.dataset.mode === S.mode));
  $('nets').querySelectorAll('button').forEach((b) => b.classList.toggle('on', b.dataset.net === S.net));
  if (d.shape === 'loft') { S.loft = new Loft(4, 6, 3); if (d.loft) { for (let i = 0; i < 24; i++) S.loft.setControl(i, d.loft.slice(3 * i, 3 * i + 3)); S.loft.edited = true; } }
  showNetParams();
  for (const id of ['supports', 'joints']) $(id).dispatchEvent(new Event('change')); // the rows that depend on them
  return d;
}

function hideFamilies() { for (const f of ['A', 'B', 'G']) if (!$('fam' + f).checked) S.viewer.setFamilyVisible(f, false); }

async function openDesign(text) {
  const d = setDesign(text);
  record();
  S.fitted = null; // a design that is opened is framed, or shown in the view it carries
  await loadShape();
  if (S.shape !== d.shape) return; // another shape was picked meanwhile
  const away = d.camera && Math.hypot(d.camera[0] - d.camera[3], d.camera[1] - d.camera[4], d.camera[2] - d.camera[5]);
  if (away > 0.01 * S.size && away < 20 * S.size) S.viewer.setCamera(d.camera); // a view with no direction, or from so far that nothing shows, keeps the fitted one
  hideFamilies();
  markExample((text || '').replace(/^#/, ''));
}

async function copyLink() {
  const b = $('share'), text = designText();
  const say = (s) => { b.textContent = s; clearTimeout(b.timer); b.timer = setTimeout(() => { b.textContent = 'Copy link'; }, 2500); };
  if (text == null) { say('Your mesh stays here'); b.title = 'A design on your own mesh cannot be shared as a link: the mesh never leaves this browser'; return; }
  const url = location.origin + location.pathname + (text ? '#' + text : '');
  try { await navigator.clipboard.writeText(url); say('Copied'); }
  catch { window.prompt('Copy this link', url); }
}

// ---------------------------------------------------------------------------
// The section bar: one tap to any block of the panel
// ---------------------------------------------------------------------------

function buildSections() {
  const bar = $('sections'), blocks = [...document.querySelectorAll('#panel > .block[id]')];
  bar.innerHTML = blocks.map((b) => `<button data-to="${b.id}">${b.querySelector('h2').firstChild.textContent.trim()}</button>`).join('');
  const buttons = [...bar.querySelectorAll('button')];
  bar.addEventListener('click', (e) => {
    const b = e.target.closest('button'); if (!b) return;
    const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
    const to = $(b.dataset.to), h = to.querySelector('h2');
    to.scrollIntoView({ block: 'start', behavior: calm ? 'auto' : 'smooth' });
    if (e.detail === 0) { h.tabIndex = -1; h.focus({ preventScroll: true }); } // by key: the next tab stop is in the section, not after the bar
  });
  let shown = null;
  const spy = () => {
    const edge = bar.getBoundingClientRect().bottom + 24;
    let i = blocks.findIndex((b) => b.getBoundingClientRect().bottom > edge);
    if (i < 0) i = blocks.length - 1;
    if (i === shown) return;
    shown = i;
    buttons.forEach((b, k) => { b.classList.toggle('on', k === i); if (k === i) b.setAttribute('aria-current', 'true'); else b.removeAttribute('aria-current'); });
    const b = buttons[i]; bar.scrollLeft = b.offsetLeft - (bar.clientWidth - b.offsetWidth) / 2; // keeps the active tab in view on a phone
  };
  $('panel').addEventListener('scroll', spy, { passive: true });
  window.addEventListener('scroll', spy, { passive: true });
  spy();
}

// ---------------------------------------------------------------------------
// Boot
// ---------------------------------------------------------------------------

function bootProgress(n, name) {
  $('boot-bar').style.width = Math.min(100, (n / 18) * 100) + '%';
  $('boot-text').textContent = name;
}

async function main() {
  const dark = matchMedia('(prefers-color-scheme: dark)').matches;
  if (dark) document.documentElement.dataset.theme = 'dark';
  $('theme').addEventListener('click', () => {
    const d = document.documentElement.dataset.theme === 'dark';
    document.documentElement.dataset.theme = d ? 'light' : 'dark';
    S.viewer?.setTheme(!d);
    if (S.lath) { drawLathPlot($('plot'), S.lath); drawUnroll($('unroll'), S.lath); }
    if (S.netData) drawQuality(S.netData, S.stats.boundaryVertices === 0);
    if (S.kin) drawKinPlot();
    if (S.pieces) { if (S.show === 'pieces') drawPieces(); drawBoards(S.pieces); }
  });

  S.viewer = new Viewer($('gl'));
  S.viewer.setTheme(dark);
  buildShapeUI();
  buildSections();
  radioGroups();
  $('examples').innerHTML = EXAMPLES.map((x) => `<button title="${x.what}">${x.name}</button>`).join('');
  showNetParams(); updateExports();

  S.kernel = new Kernel();
  S.kernel.onWorking = working;
  const info = await S.kernel.boot(bootProgress);
  $('version').textContent = info.version + ' · wasm worker · boot ' + info.bootMs + ' ms';
  $('boot').classList.add('hidden');

  // cancel: kill the worker and reboot, then reload the current shape
  $('cancel').addEventListener('click', async () => {
    busy(true, 'restarting kernel…');
    try { await S.kernel.restart(); S.busy = 1; await applyShape(false); } finally { busy(false); }
  });

  // viewer interactions
  S.viewer.onPickCurve = (o) => {
    if (S.picking) return;
    S.selected = o;
    S.viewer.selectCurve(o);
    if (o) analyseSelected(); else { $('lath-result').classList.add('hidden'); S.viewer.clearOverlay('sweep'); }
    updateExports();
  };
  S.viewer.onHover = (o) => {
    if (!o) { $('hud-hover').textContent = ''; return; }
    const pts = o.points; let L = 0; for (let i = 1; i < pts.length; i++) L += Math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1], pts[i][2] - pts[i - 1][2]);
    if (S.show === 'motion') { // a kinetic state is on screen: its laths, this state's strain and the envelope over the motion
      const st = S.kin.states[S.kinShown ?? 0], l = (o.family === 'A' ? 0 : st.a.length) + o.index;
      const u = st.lathUtil?.[l], e = S.kin.envelope?.[l];
      $('hud-hover').textContent = `family ${o.family} #${o.index} · length ${fmt(L * toMetres(), 2)} m` + (u != null ? ` · utilization ${fmt(u, 2)} at fold ${st.fold.toFixed(2)}` : '') +
        (e != null ? ` · envelope ${fmt(e, 2)} at fold ${S.kin.states[S.kin.envelopeState[l]].fold.toFixed(2)} (${KIN_SOURCE[S.kin.envelopeSource[l]] || '—'})` : '');
      return;
    }
    const f = currentFamilies();
    const stress = S.show === 'structure';
    const u = (stress ? S.frame.lathUtilization : S.lathUtil)?.[(o.family === 'A' ? 0 : o.family === 'B' ? f.a.length : f.a.length + f.b.length) + o.index];
    $('hud-hover').textContent = `family ${o.family} #${o.index} · length ${fmt(L * toMetres(), 2)} m` + (u != null ? ` · ${stress ? 'stress ' : ''}utilization ${fmt(u, 2)}` : '') + ' · click for the lath';
  };
  S.viewer.onPickVertex = async (p, shift) => {
    if (S.picking && !shift) { togglePicked(p); return; }
    if (!shift) return;
    S.seed = await K('nearestVertex', p[0], p[1], p[2]);
    record(); remember(); // the release's own remember() may have run before the kernel answered
    await updateSeedHandle();
    if (S.net !== 'none') traceNet();
  };
  const moved = () => remember();
  modelKeys($('gl'), {
    turn: (x, y) => { S.viewer.turn(x * Math.PI / 18, y * Math.PI / 18); moved(); },
    pan: (x, y) => { S.viewer.pan(x * 0.06, y * 0.06); moved(); },
    zoom: (f) => { S.viewer.zoom(f); moved(); },
    view: () => { S.viewer.view('iso'); moved(); },
    lath: (by) => {
      const seen = S.viewer.carried ? [] : S.viewer.curveObjects.filter((o) => o.line.visible);
      if (!seen.length) { say(S.show === 'pieces' ? 'Choose net over the model to step through the laths' : 'No laths to step through'); return; }
      const i = seen.indexOf(S.viewer.selected), o = seen[i < 0 ? (by > 0 ? 0 : seen.length - 1) : (i + by + seen.length) % seen.length];
      S.viewer.onPickCurve(o); S.viewer.onHover(o);
      say($('hud-hover').textContent.replace(' · click for the lath', ''));
    },
    clear: () => { if (S.viewer.selected) { S.viewer.onPickCurve(null); S.viewer.onHover(null); } },
  });
  $('seed-clear').addEventListener('click', async () => { S.seed = -1; await updateSeedHandle(); if (S.net !== 'none') traceNet(); });
  S.viewer.onHandleDrag = (id, p) => { S.loft.setControl(id, p); S.loft.edited = true; loadShape({ light: true }); };
  S.viewer.onHandleDragEnd = () => { if (S.net !== 'none') scheduleNet(); };
  S.viewer.onDirectionDrag = (d) => { S.dir = d; };
  S.viewer.onDirectionDragEnd = () => { if (S.net !== 'none') traceNet(); };
  $('shown').innerHTML = Object.entries(RESULTS).map(([k, what]) => `<button data-show="${k}" title="Show ${what}">${k}</button>`).join('');
  $('shown').addEventListener('click', async (e) => {
    const b = e.target.closest('button'), kind = b?.dataset.show; if (!b) return;
    if (S.want) S.want.show = null; // what is on the model is chosen now
    if (kind !== 'net' && isPending(kind)) { try { await bring(kind); } catch (x) { if (x.message !== 'cancelled') throw x; } } else showResult(kind);
    refresh();
  });
  document.querySelectorAll('.cam [data-view]').forEach((b) => b.addEventListener('click', () => S.viewer.view(b.dataset.view)));

  // analysis
  $('modes').addEventListener('click', (e) => {
    const b = e.target.closest('button'); if (!b) return;
    $('modes').querySelectorAll('button').forEach((x) => x.classList.toggle('on', x === b));
    S.mode = b.dataset.mode; applyMode();
  });
  $('smooth').addEventListener('input', (e) => { e.target.nextElementSibling.value = e.target.value; });
  $('smooth').addEventListener('change', (e) => { S.smooth = +e.target.value; S.curv = null; applyMode(); });
  for (const id of ['dirs', 'umb', 'wire']) $(id).addEventListener('change', applyMode);
  $('opacity').addEventListener('input', (e) => { e.target.nextElementSibling.value = e.target.value; applyOpacity(); });

  // a setting of the net shows on the net: leave a result first (the family switches act on all of them)
  for (const ev of ['input', 'change']) $('net-block').addEventListener(ev, (e) => { if (S.show !== 'net' && !/^fam[ABG]$/.test(e.target.id)) { S.left = S.show; showResult('net'); } }, true);
  $('net-block').addEventListener('change', () => { S.left = null; }); // a setting that traced no net leaves the net on the model

  // nets
  $('nets').addEventListener('click', (e) => {
    const b = e.target.closest('button'); if (!b) return;
    $('nets').querySelectorAll('button').forEach((x) => x.classList.toggle('on', x === b));
    S.net = b.dataset.net; showNetParams();
    $('upright').checked = S.net === 'asymptotic'; // asymptotic laths stand upright, geodesic laths lie flat
    traceNet();
  });
  $('layouts').addEventListener('click', (e) => {
    const b = e.target.closest('button'); if (!b) return;
    $('layouts').querySelectorAll('button').forEach((x) => x.classList.toggle('on', x === b));
    S.layout = +b.dataset.layout;
    showNetParams();
    if (S.net !== 'none') traceNet();
  });
  document.querySelectorAll('#net-params input[type=range]').forEach((inp) => {
    inp.addEventListener('input', () => { if (inp.nextElementSibling?.tagName === 'OUTPUT' && !inp.nextElementSibling.id) inp.nextElementSibling.value = inp.value; updateSpacingReadout(); });
    if (inp.id !== 'lockangle') inp.addEventListener('change', () => { if (S.net !== 'none') traceNet(); });
  });
  // the angle map and the labels redraw from the data in hand: no new trace
  $('lockangle').addEventListener('input', () => { showAngleMap(); if (S.netData?.chebyshev) traceNetStatsOnly(); });
  $('anglemap').addEventListener('change', showAngleMap);
  $('isolabels').addEventListener('change', showIsoLabels);
  document.querySelectorAll('.presets [data-sp]').forEach((b) => b.addEventListener('click', () => { $('spacing').value = b.dataset.sp; updateSpacingReadout(); if (S.net !== 'none') traceNet(); }));
  $('isofield').addEventListener('change', () => { if (S.net === 'isocurves') traceNet(); });
  for (const id of ['continuous', 'jacobi']) $(id).addEventListener('change', () => { if (S.net !== 'none') traceNet(); });
  $('fromborder').addEventListener('change', () => { showNetParams(); if (S.net !== 'none') traceNet(); });
  $('crossings').addEventListener('change', showCrossings);
  $('panels').addEventListener('change', () => runPanels(false));
  $('panels-fixborder').addEventListener('change', () => { if (S.panels?.planarized) runPanels(true); });
  $('planarize').addEventListener('click', () => { $('panels').checked = true; showResult('net'); runPanels(true); });
  const famToggle = (f, id) => () => { if (S.show === 'pieces') { S.viewer.setOverlayVisible(`piece${f}0`, $(id).checked); S.viewer.setOverlayVisible(`piece${f}1`, $(id).checked); } else S.viewer.setFamilyVisible(f, $(id).checked); };
  $('key-fams').addEventListener('click', (e) => { const b = e.target.closest('button'); if (b) $('fam' + b.dataset.fam).click(); }); // the panel's own switch, so undo and the results follow
  for (const f of ['A', 'B', 'G']) $('fam' + f).addEventListener('change', showKey);
  $('help-open').addEventListener('click', () => showHelp($('help').classList.contains('hidden')));
  $('help-close').addEventListener('click', () => showHelp(false));
  $('stage').addEventListener('keydown', (e) => { if (e.key === 'Escape') showHelp(false); });
  $('famA').addEventListener('change', famToggle('A', 'famA'));
  $('famB').addEventListener('change', famToggle('B', 'famB'));

  // laths
  document.querySelectorAll('#lath-block input[type=range]').forEach((inp) => {
    inp.addEventListener('input', () => { inp.nextElementSibling.value = inp.value; });
    inp.addEventListener('change', () => { if (S.selected) analyseSelected(); if ($('colorutil').checked || $('solid').checked) runLathAll(); });
  });
  for (const id of ['upright', 'section', 'align']) $(id).addEventListener('change', () => { if (S.selected) analyseSelected(); if ($('colorutil').checked || $('solid').checked) runLathAll(); });
  $('solid').addEventListener('change', () => { showResult('net'); if ($('solid').checked || $('colorutil').checked) runLathAll(); else S.viewer.clearOverlay('sweepAll'); });
  $('colorutil').addEventListener('change', () => { if ($('colorutil').checked) { showResult('net'); runLathAll(); } else { S.lathUtil = null; showResult('net'); if (S.netData) drawQuality(S.netData, S.stats.boundaryVertices === 0); } });
  $('span').addEventListener('input', (e) => { e.target.nextElementSibling.value = e.target.value; });
  $('span').addEventListener('change', () => { if (S.netData) { traceNetStatsOnly(); if ($('colorutil').checked || $('solid').checked) runLathAll(); } });

  // web / AAG
  $('diagonals').addEventListener('change', async () => {
    if (!S.netData?.web) return;
    if (!$('diagonals').checked) S.aag = null;
    await withBusy('diagonals…', async () => {
      await K('useDiagonals', $('diagonals').checked && !S.aag);
      S.lathUtil = null; dropResults(); showResult('net');
      if ($('colorutil').checked || $('solid').checked) await runLathAll();
      await follow();
    });
  });
  $('aag').addEventListener('click', runAag);
  $('symmetry').addEventListener('change', () => { if (S.net === 'asymptotic') traceNet(); });
  $('famG').addEventListener('change', famToggle('G', 'famG'));

  // structure
  $('frame').addEventListener('click', () => runFrame().then(() => refresh()));
  $('deformed').addEventListener('change', () => { if (S.frame) showResult('structure'); });
  $('defscale').addEventListener('change', () => { if (S.frame) showResult('structure'); });
  for (const id of ['load', 'area', 'band', 'jk']) $(id).addEventListener('input', (e) => { e.target.nextElementSibling.value = e.target.value; });
  const structRows = () => {
    $('band-row').classList.toggle('hidden', $('supports').value !== 'lowest');
    $('pick-row').classList.toggle('hidden', $('supports').value !== 'picked');
    $('jk-row').classList.toggle('hidden', $('joints').value !== 'k');
    if ($('supports').value !== 'picked' && S.picking) { S.picking = false; $('pick').classList.remove('on'); }
  };
  $('supports').addEventListener('change', structRows);
  $('joints').addEventListener('change', structRows);
  structRows();
  $('pick').addEventListener('click', () => { S.picking = !S.picking; $('pick').classList.toggle('on', S.picking); $('pick').textContent = S.picking ? 'picking… (click again to stop)' : 'pick supports'; showPicked(); });
  $('pick-clear').addEventListener('click', () => { S.picked = []; showPicked(); });

  // kinetics
  $('drives').addEventListener('click', (e) => {
    const b = e.target.closest('button'); if (!b) return;
    $('drives').querySelectorAll('button').forEach((x) => x.classList.toggle('on', x === b));
    S.drive = b.dataset.drive;
    // each drive has its own natural amplitude: 1 = completely flat for the press, ±0.35 for the others; the deployment has none
    const amp = S.drive === 'flatten' ? 1 : 0.35;
    $('kamp').value = amp; $('kamp').nextElementSibling.value = amp;
    $('kamp').closest('.row').classList.toggle('hidden', S.drive === 'deploy');
    $('ktarget-row').classList.toggle('hidden', S.drive !== 'deploy');
  });
  $('ktarget').addEventListener('click', (e) => {
    const b = e.target.closest('button'); if (!b) return;
    $('ktarget').querySelectorAll('button').forEach((x) => x.classList.toggle('on', x === b));
  });
  for (const id of ['kamp', 'kstiff', 'ksteps']) $(id).addEventListener('input', (e) => { e.target.nextElementSibling.value = e.target.value; });
  $('kinrun').addEventListener('click', () => runKinetics().then(() => refresh()));
  $('kitrun').addEventListener('click', () => runKit().then(() => refresh()));
  $('piecesrun').addEventListener('click', () => runPieces().then(() => refresh()));
  for (const id of ['pstock', 'psplice', 'pmargin', 'pkerf']) $(id).addEventListener('input', (e) => { e.target.nextElementSibling.value = e.target.value; });
  $('kitzip').addEventListener('click', downloadKit);
  for (const id of ['kclear', 'kwidth', 'kthick']) $(id).addEventListener('input', (e) => { e.target.nextElementSibling.value = e.target.value; });
  $('kscale').addEventListener('change', () => $('kmodel').classList.toggle('hidden', $('kscale').value === '1'));
  $('kcolour').addEventListener('click', (e) => {
    const b = e.target.closest('button'); if (!b) return;
    $('kcolour').querySelectorAll('button').forEach((x) => x.classList.toggle('on', x === b));
    S.kinColour = b.dataset.kc;
    if (S.kin) showResult('motion');
  });
  $('kfold').addEventListener('input', () => { if (S.show !== 'motion') showResult('motion'); stopKinetics(); showKinState(+$('kfold').value); drawKinPlot(); });
  $('krecord').addEventListener('click', () => recordKinetics());
  if (!recordingMime()) { $('krecord').disabled = true; $('krecord').title = 'This browser cannot record the viewport (no MediaRecorder)'; }
  $('kplay').addEventListener('click', () => {
    if (S.kinTimer) { settleMotion(S.kinShown); return; }
    if (!S.kin) return;
    if (S.show !== 'motion') showResult('motion');
    playMotion();
  });
  $('pplay').addEventListener('click', () => $('kplay').click());
  // the fold over the model follows the finger between the states and comes to rest on the nearest; the arrow keys go state by state
  $('pfold').addEventListener('input', () => { stopKinetics(); poseMotion(+$('pfold').value); });
  $('pfold').addEventListener('change', () => settleMotion(Math.round($('pfold').value)));
  $('pfold').addEventListener('keydown', (e) => {
    const last = S.kin.states.length - 1, k = { ArrowRight: S.kinShown + 1, ArrowUp: S.kinShown + 1, PageUp: S.kinShown + 1, ArrowLeft: S.kinShown - 1, ArrowDown: S.kinShown - 1, PageDown: S.kinShown - 1, Home: 0, End: last }[e.key];
    if (k === undefined) return;
    e.preventDefault(); settleMotion(Math.max(0, Math.min(last, k)));
  });

  // file
  const loadFile = async (file) => {
    try {
      const g = await readMeshFile(file);
      S.file = g; S.seed = -1;
      S.shape = 'file'; renderShapeParams();
      record();
      await loadShape();
      remember();
    } catch (err) { alert(err.message); }
  };
  $('file').addEventListener('change', (e) => { if (e.target.files[0]) loadFile(e.target.files[0]); });
  $('weld').addEventListener('change', () => { if (S.shape === 'file') loadShape(); });
  let dragDepth = 0;
  document.addEventListener('dragenter', (e) => { e.preventDefault(); dragDepth++; $('drop').classList.remove('hidden'); });
  document.addEventListener('dragleave', () => { if (--dragDepth <= 0) { dragDepth = 0; $('drop').classList.add('hidden'); } });
  document.addEventListener('dragover', (e) => e.preventDefault());
  document.addEventListener('drop', (e) => { e.preventDefault(); dragDepth = 0; $('drop').classList.add('hidden'); if (e.dataTransfer.files[0]) loadFile(e.dataTransfer.files[0]); });

  // export
  $('dl-mesh').addEventListener('click', () => save.text(`mite-${S.shape}.obj`, meshToOBJ(S.vertices, S.triangles, S.shape, fileScale())));
  $('dl-curves').addEventListener('click', () => save.text(fileName(shownName(), 'obj'), curvesToOBJ(shownCurves(), fileScale())));
  $('dl-dxf').addEventListener('click', () => save.text(fileName(shownName(), 'dxf'), curvesToDXF(shownCurves(), fileScale(), S.shape !== 'file'), 'application/dxf'));
  $('dl-pattern').addEventListener('click', downloadPatterns);
  $('dl-png').addEventListener('click', downloadPicture);
  $('dl-recipe').addEventListener('click', () => { updateRecipe(); $('recipe').classList.toggle('hidden'); });

  window.addEventListener('keydown', (e) => { if (e.key === 'f' && !e.target.closest('input,select,textarea')) S.viewer.view('iso'); });

  // the address follows the design; a pasted address or an example opens one
  for (const ev of ['change', 'click']) $('panel').addEventListener(ev, (e) => {
    record(e); remember(); updateExports();
    if (e.target.closest('.btn')) markOld(); // the runs themselves
    else refresh(e.target.closest('.block')?.id.replace(/-block$/, '').replace('kinetics', 'motion'));
  });
  S.viewer.controls.addEventListener('end', remember);
  $('gl').addEventListener('pointerup', () => { record(); remember(); $('stage').classList.add('used'); });
  $('examples').addEventListener('click', (e) => {
    const i = [...$('examples').children].indexOf(e.target.closest('button'));
    if (i >= 0) { S.solvedOn = null; openDesign(EXAMPLES[i].hash); } // an example starts from its net
  });
  $('share').addEventListener('click', copyLink);
  $('undo').addEventListener('click', () => step(-1));
  $('redo').addEventListener('click', () => step(1));
  window.addEventListener('keydown', (e) => {
    if (!(e.ctrlKey || e.metaKey) || e.altKey || e.target.closest?.('input[type=number], input[type=text], textarea')) return; // a typed number has its own undo
    const k = e.key.toLowerCase(), by = k === 'z' ? (e.shiftKey ? 1 : -1) : k === 'y' && !e.shiftKey ? 1 : 0;
    if (!by) return;
    e.preventDefault(); step(by);
  });
  window.addEventListener('hashchange', () => { S.solvedOn = null; openDesign(location.hash); });

  // The design (the address, or the default: a saddle with its asymptotic web) is set
  // before the first shape loads, so the load itself traces the net with the loaded
  // mesh's size instead of a second, racing call.
  window.__mite = S; // for tests
  window.__miteUtilColour = utilizationColor;
  window.__miteSelectShape = (k) => selectShape(k);
  await openDesign(location.hash);
}

main().catch((e) => { console.error(e); $('boot-text').textContent = 'Failed to start: ' + (e.message || e); });
