// The joints on the unrolled laths: where another lath crosses, in the flat
// coordinates of the pattern. Joints come from the kernel as arrays (Joints in
// Api.cs); the axis of a pattern has one point per station of its lath.

const FAMILY = ['A', 'B', 'G'];

/** The crossings by lath, 'A3' → [{ segment, param, other: 'B5', along, across }], in the order they are met. */
export function jointsByLath(j) {
  const of = new Map(), add = (f, i, mark) => { const k = FAMILY[f] + i; if (!of.has(k)) of.set(k, []); of.get(k).push(mark); };
  for (let i = 0; i < j.familyA.length; i++) {
    add(j.familyA[i], j.curveA[i], { segment: j.segmentA[i], param: j.paramA[i], other: FAMILY[j.familyB[i]] + j.curveB[i], along: j.along[i], across: j.acrossA[i] });
    add(j.familyB[i], j.curveB[i], { segment: j.segmentB[i], param: j.paramB[i], other: FAMILY[j.familyA[i]] + j.curveA[i], along: j.along[i], across: j.acrossB[i] });
  }
  for (const marks of of.values()) marks.sort((a, b) => a.segment + a.param - b.segment - b.param);
  return of;
}

/**
 * The marks of one lath on its pattern: [{ s, at: [x, y], axis: [x, y], lines: [[p, q]], others: ['B5'] }],
 * `s` the distance along the axis.
 * Laths that cross at the same place share a mark. On an upright lath the other one stands across the strip
 * whatever their angle; on a flat one it lies over it at that angle. `points` are the stations of the lath.
 */
export function marksOn(marks, { points, unrollCenter: c, width, upright }) {
  const index = [0]; // the unroll drops stations that repeat the one before
  for (let i = 1, kept = points[0]; i < points.length; i++) {
    const far = (points[i][0] - kept[0]) ** 2 + (points[i][1] - kept[1]) ** 2 + (points[i][2] - kept[2]) ** 2 > 1e-24;
    index.push(index[i - 1] + (far ? 1 : 0)); if (far) kept = points[i];
  }
  const arc = [0]; for (let i = 1; i < c.length; i++) arc.push(arc[i - 1] + Math.hypot(c[i][0] - c[i - 1][0], c[i][1] - c[i - 1][1]));
  const out = [], total = arc.at(-1);
  for (const m of marks || []) {
    const i = Math.min(index[m.segment], c.length - 2), [a, b] = [c[i], c[i + 1]], d = [b[0] - a[0], b[1] - a[1]], len = Math.hypot(...d) || 1;
    const turn = m.param < 1e-3 ? i - 1 : m.param > 1 - 1e-3 ? i + 1 : i, e = c[turn + 1] && c[turn] ? [c[turn + 1][0] - c[turn][0], c[turn + 1][1] - c[turn][1]] : d, el = Math.hypot(...e) || 1;
    const mean = [d[0] / len + e[0] / el, d[1] / len + e[1] / el], ml = Math.hypot(...mean) || 1; // at a station, where the lath turns, between its two segments (Heading in Api.cs)
    const axis = [mean[0] / ml, mean[1] / ml], side = [-axis[1], axis[0]], at = [a[0] + m.param * d[0], a[1] + m.param * d[1]];
    const sin = upright ? 1 : Math.sign(m.across || 1) * Math.max(Math.abs(m.across), 0.15), cos = upright ? 0 : m.along; // below 9° the line would run on along the lath
    const half = width / 2 / Math.abs(sin), dir = [cos * axis[0] + sin * side[0], cos * axis[1] + sin * side[1]];
    const s = arc[i] + m.param * len, ends = Math.abs(cos) < 1e-9 ? [-half, half] : [-s / cos, (total - s) / cos].sort((x, y) => x - y); // the line stops where the lath does
    const line = [Math.max(-half, ends[0]), Math.min(half, ends[1])].map((t) => [at[0] + t * dir[0], at[1] + t * dir[1]]);
    const same = out.find((o) => Math.hypot(o.at[0] - at[0], o.at[1] - at[1]) < 0.05 * width);
    if (!same) out.push({ s, at, axis, lines: [line], others: [m.other] });
    else { same.others.push(m.other); if (!upright) same.lines.push(line); }
  }
  return out;
}
