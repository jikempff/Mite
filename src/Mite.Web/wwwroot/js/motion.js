// The motion between its solved states, for the eye: figures, colours at rest and exports come from the states.

/** How far along the motion is at a share p of its time: at rest at both ends. */
export const ease = (p) => p * p * (3 - 2 * p);
/** The share of the time at which it is x along. */
export const easeBack = (x) => 0.5 - Math.sin(Math.asin(1 - 2 * Math.min(1, Math.max(0, x))) / 3);

/**
 * The mechanism at t, counted in states (2.5 = halfway from the third to the fourth): every point on the smooth curve
 * through its own places in the four states around t (Catmull & Rom 1974), which passes through each solved state.
 * → { a, b, util, fold }, with util null when the laths carry no strain.
 */
export function between(states, t) {
  const last = states.length - 1, i = Math.min(Math.max(0, Math.floor(t)), Math.max(0, last - 1)), u = Math.min(1, Math.max(0, t - i));
  const s = [i - 1, i, i + 1, i + 2].map((k) => states[Math.min(last, Math.max(0, k))]);
  const w = [u * (u * (2 - u) - 1) / 2, (u * u * (3 * u - 5) + 2) / 2, u * (u * (4 - 3 * u) + 1) / 2, u * u * (u - 1) / 2];
  const family = (f) => s[1][f].map((c, l) => c.map((_, j) => [0, 1, 2].map((k) => w[0] * s[0][f][l][j][k] + w[1] * s[1][f][l][j][k] + w[2] * s[2][f][l][j][k] + w[3] * s[3][f][l][j][k])));
  const mix = (x, y) => x + u * (y - x);
  return { a: family('a'), b: family('b'), util: s[1].lathUtil?.length ? s[1].lathUtil.map((x, l) => mix(x, s[2].lathUtil[l])) : null, fold: mix(s[1].fold, s[2].fold) };
}
