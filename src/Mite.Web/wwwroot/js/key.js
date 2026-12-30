// The key over the model: which colour is which family, how many laths it has and
// what these curves mean for a builder, in plain words. The words for each net
// live here; app.js says when the laths carry their family colours.

const WHAT = {
  asymptotic: 'Asymptotic laths stand upright on the surface and can be cut from straight strips.',
  conjugate: 'Curvature lines cross at right angles; the panels between them are nearly flat.',
  geodesic: 'Geodesic laths lie flat on the surface and can be cut from straight strips.',
  geodesicBoth: 'Geodesic laths lie flat on the surface and can be cut from straight strips.',
  streamMax: 'Each curve follows the direction of the largest curvature, k1.',
  streamMin: 'Each curve follows the direction of the smallest curvature, k2.',
  chebyshev: 'Every edge has the same length, so a flat grid can be bent into this shape.',
  isocurves: 'Each curve joins points where the surface has the same value.',
};

/** The sentence for a net; `diagonals`: its third family is drawn; `pieces`: its laths are cut. */
export function netWords(net, { diagonals = false, pieces = false } = {}) {
  if (pieces) return 'Each lath is cut into pieces, shown full and pale in turn.';
  return WHAT[net] + (diagonals ? ' The third family lies flat on them.' : '');
}

/** The buttons of the key: `families` = [{ id: 'A', count, on }]; a family without laths has none. */
export function keyButtons(families, noun = 'lath') {
  return families.filter((f) => f.count > 0).map((f) => {
    const n = `${f.count} ${noun}${f.count === 1 ? '' : 's'}`, does = f.on ? 'Hide' : 'Show';
    return `<button data-fam="${f.id}" aria-pressed="${f.on}" aria-label="family ${f.id}, ${n}" title="${does} family ${f.id}"><i class="sw sw${f.id}"></i>family ${f.id} <span>${f.count}</span></button>`;
  }).join('');
}
