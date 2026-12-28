// Curves that ride along with a surface while it changes shape: every point keeps its place in the triangle it
// lies on, so a drag moves the net at once and the trace can wait until the drag pauses.

/**
 * Is vertex i of one mesh the same place of the surface as vertex i of the other? Same count, and the same
 * triangles; a quad (two triangles in a row) may be cut along its other diagonal, as many shapes do while they change.
 */
export function sameGrid(countA, trisA, countB, trisB) {
  if (countA !== countB || trisA.length !== trisB.length) return false;
  for (let i = 0; i < trisA.length; i += 6) {
    const a = trisA.subarray(i, i + 6), b = trisB.subarray(i, i + 6);
    if (!a.every((x) => b.includes(x)) || !b.every((x) => a.includes(x))) return false;
  }
  return true;
}

/**
 * The place of points on a mesh: three vertices and their weights each. `find(points)` takes [[x, y, z], …] and
 * returns {ids, w}, or null when a point has no triangle nearby (it is not on this surface).
 */
export function surfaceFinder(vertices, triangles) {
  let edge = 0;
  for (let t = 0; t < triangles.length; t += 3) edge += Math.hypot(...[0, 1, 2].map((k) => vertices[3 * triangles[t] + k] - vertices[3 * triangles[t + 1] + k]));
  const cell = Math.max(1e-9, 1.5 * edge / Math.max(1, triangles.length / 3));
  const at = (x) => Math.floor(x / cell), key = (i, j, k) => `${i},${j},${k}`, grid = new Map();
  for (let t = 0; t < triangles.length; t += 3) {
    const lo = [], hi = [];
    for (let k = 0; k < 3; k++) {
      const a = vertices[3 * triangles[t] + k], b = vertices[3 * triangles[t + 1] + k], c = vertices[3 * triangles[t + 2] + k];
      lo.push(at(Math.min(a, b, c))); hi.push(at(Math.max(a, b, c)));
    }
    for (let i = lo[0]; i <= hi[0]; i++) for (let j = lo[1]; j <= hi[1]; j++) for (let k = lo[2]; k <= hi[2]; k++) {
      const id = key(i, j, k), list = grid.get(id); if (list) list.push(t); else grid.set(id, [t]);
    }
  }
  const w = [0, 0, 0];
  /** Squared distance of p to triangle t; leaves the weights of the nearest point (clamped into the triangle) in w. */
  const measure = (p, t) => {
    const a = 3 * triangles[t], b = 3 * triangles[t + 1], c = 3 * triangles[t + 2], V = vertices;
    const ux = V[b] - V[a], uy = V[b + 1] - V[a + 1], uz = V[b + 2] - V[a + 2], vx = V[c] - V[a], vy = V[c + 1] - V[a + 1], vz = V[c + 2] - V[a + 2];
    const px = p[0] - V[a], py = p[1] - V[a + 1], pz = p[2] - V[a + 2];
    const uu = ux * ux + uy * uy + uz * uz, uv = ux * vx + uy * vy + uz * vz, vv = vx * vx + vy * vy + vz * vz, pu = px * ux + py * uy + pz * uz, pv = px * vx + py * vy + pz * vz;
    const det = uu * vv - uv * uv; if (!(det > 1e-12 * uu * vv)) return Infinity;
    w[1] = Math.max(0, (vv * pu - uv * pv) / det); w[2] = Math.max(0, (uu * pv - uv * pu) / det);
    const s = w[1] + w[2]; if (s > 1) { w[1] /= s; w[2] /= s; }
    w[0] = 1 - w[1] - w[2];
    return (px - w[1] * ux - w[2] * vx) ** 2 + (py - w[1] * uy - w[2] * vy) ** 2 + (pz - w[1] * uz - w[2] * vz) ** 2;
  };
  return (points) => {
    const ids = new Uint32Array(3 * points.length), weights = new Float32Array(3 * points.length);
    for (let n = 0; n < points.length; n++) {
      const p = points[n], c = [at(p[0]), at(p[1]), at(p[2])];
      let best = Infinity;
      for (let ring = 0; ring < 2 && best === Infinity; ring++) {
        for (let i = -ring; i <= ring; i++) for (let j = -ring; j <= ring; j++) for (let k = -ring; k <= ring; k++) {
          for (const t of grid.get(key(c[0] + i, c[1] + j, c[2] + k)) || []) {
            const d = measure(p, t);
            if (d < best) { best = d; ids.set([triangles[t], triangles[t + 1], triangles[t + 2]], 3 * n); weights.set(w, 3 * n); }
          }
        }
      }
      if (best === Infinity) return null;
    }
    return { ids, w: weights };
  };
}

/** The same places on the mesh as it is now: [[x, y, z], …]. */
export function placeOn({ ids, w }, vertices) {
  const out = [];
  for (let n = 0; n < ids.length; n += 3) out.push([0, 1, 2].map((k) => w[n] * vertices[3 * ids[n] + k] + w[n + 1] * vertices[3 * ids[n + 1] + k] + w[n + 2] * vertices[3 * ids[n + 2] + k]));
  return out;
}
