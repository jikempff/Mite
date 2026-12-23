// A design as text: the shape, the net and every setting that differs from its
// default, written into the page address after "#". Copying the address shares
// the design, reloading the page keeps it, and the examples at the top of the
// panel are addresses of the same kind.
//
// The address comes from outside, so nothing in it is trusted: every key is
// looked up in a list, numbers are clamped to their slider's range and unknown
// values are dropped.

/** Controls whose value belongs to the design (ids in index.html). */
export const CONTROLS = [
  'res', 'span', 'smooth', 'opacity', 'dirs', 'umb', 'wire',
  'spacing', 'edge', 'count', 'famangle', 'lockangle', 'symmetry', 'diagonals', 'minangle', 'levels', 'isofield', 'isolabels', 'anglemap',
  'continuous', 'crossings', 'panels', 'jacobi', 'fromborder', 'borderangle', 'famA', 'famB', 'famG',
  'width', 'thick', 'align', 'section', 'solid', 'colorutil', 'strain',
  'supports', 'band', 'suptype', 'joints', 'jk', 'material', 'area', 'load',
];

const LOFT_POINTS = 24;

export const EXAMPLES = [
  { name: 'Straight laths', what: 'Hyperbolic paraboloid: every asymptotic lath is a straight line', hash: '' }, // the text of each is what encodeDesign writes, so the active one is marked
  { name: 'Lath strain', what: 'Catenoid: each lath coloured by how close it is to breaking', hash: 's=catenoid&opacity=0.25&thick=28&colorutil=1' },
  { name: 'Three families', what: 'Three-fold Enneper surface: upright A and B laths with flat geodesic diagonals', hash: 's=enneper3&diagonals=1' },
  { name: 'Elastic grid', what: 'Dome covered by a flat lattice of equal cells: where the grid shears towards locking', hash: 's=dome&n=chebyshev&count=10' },
  { name: 'Flat panels', what: 'Wave: panels between curvature lines, coloured by how far each is from flat', hash: 's=wave&n=conjugate&panels=1' },
];

const isCheck = (el) => el.type === 'checkbox';
const defaultOf = (el) => isCheck(el) ? (el.defaultChecked ? '1' : '0')
  : el.tagName === 'SELECT' ? ([...el.options].find((o) => o.defaultSelected) || el.options[0]).value
  : el.defaultValue;
const valueOf = (el) => isCheck(el) ? (el.checked ? '1' : '0') : el.value;

/** Shows a slider's value in the output beside it (outputs with an id have their own text). */
function echo(el) { const o = el.nextElementSibling; if (o?.tagName === 'OUTPUT' && !o.id) o.value = el.value; }

/** Puts a value from outside into a control; a value the control does not offer leaves its default. */
export function setControl(el, value) {
  let v = defaultOf(el);
  if (value != null) {
    if (isCheck(el)) v = value === '1' ? '1' : '0';
    else if (el.tagName === 'SELECT') { if ([...el.options].some((o) => o.value === value)) v = value; }
    else if (value !== '' && Number.isFinite(+value)) v = value;
  }
  if (isCheck(el)) el.checked = v === '1'; else el.value = v; // a range input clamps to its own min / max / step
  echo(el);
}

const round = (x, d = 3) => +(+x).toFixed(d);

/**
 * The design as address text; '' for the page's first design.
 * @param {object} d {shape, params, defaults, mode, net, layout, seed, dir, loft, camera, upright}
 */
export function encodeDesign(d, byId) {
  const q = [];
  const put = (k, v) => q.push(`${k}=${encodeURIComponent(v).replace(/%2C/g, ',')}`);
  if (d.shape !== 'saddle') put('s', d.shape);
  if (d.params.some((v, i) => v !== d.defaults[i])) put('p', d.params.map((v) => round(v)).join(','));
  if (d.loft) put('c', d.loft.map((x) => round(x)).join(','));
  if (d.mode !== 'shaded') put('m', d.mode);
  if (d.net !== 'asymptotic') put('n', d.net);
  if (d.layout !== 3) put('l', d.layout);
  if (d.seed >= 0) put('seed', d.seed);
  if (d.dir) put('dir', d.dir.map((x) => round(x)).join(','));
  if (d.upright !== (d.net === 'asymptotic')) put('upright', d.upright ? 1 : 0);
  for (const id of CONTROLS) {
    const el = byId(id), v = valueOf(el);
    if (v !== defaultOf(el) && !(id === 'supports' && v === 'picked')) put(id, v); // picked points are not in the address
  }
  if (d.camera) put('cam', d.camera.map((x) => round(x, 2)).join(','));
  return q.join('&');
}

/** Reads address text. Every field is checked; missing or bad ones come back as null. `own` allows the visitor's own mesh, which only undo may ask for. */
export function decodeDesign(text, { shapes, modes, nets, layouts, own = false }) {
  const q = new URLSearchParams((text || '').replace(/^#/, ''));
  const numbers = (k, n) => {
    const raw = q.get(k); if (!raw) return null;
    const a = raw.split(',').map((x) => x === '' ? NaN : +x);
    return (n == null || a.length === n) && a.every((x) => Number.isFinite(x) && Math.abs(x) < 1e4) ? a : null;
  };
  const one = (k, list, fallback) => list.includes(q.get(k)) ? q.get(k) : fallback;
  const shape = one('s', Object.keys(shapes).filter((k) => own || k !== 'file'), 'saddle');
  const given = numbers('p', shapes[shape].params.length);
  const params = shapes[shape].params.map(([, min, max, val], i) => given ? Math.min(max, Math.max(min, given[i])) : val);
  const net = one('n', nets, 'asymptotic');
  const seed = /^\d{1,7}$/.test(q.get('seed') || '') ? +q.get('seed') : -1;
  const dir = numbers('dir', 3);
  const controls = {};
  for (const id of CONTROLS) if (q.has(id) && !(id === 'supports' && q.get(id) === 'picked')) controls[id] = q.get(id);
  return {
    shape, params, net, seed, controls,
    mode: one('m', modes, 'shaded'),
    layout: +one('l', layouts, '3'),
    loft: shape === 'loft' ? numbers('c', 3 * LOFT_POINTS) : null,
    dir: dir && Math.hypot(...dir) > 1e-6 ? dir : null,
    upright: q.has('upright') ? q.get('upright') === '1' : net === 'asymptotic',
    camera: numbers('cam', 6),
  };
}
